using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jTitleStore(Neo4jTransactions transactions)
{
    internal const string Movie = "Movie";
    internal const string Series = "Series";

    // Hold the title's write lock until commit, including while checking or cascading ratings.
    internal const string LockTitle = "SET title._writeLock = true REMOVE title._writeLock";

    // The index seek before the lock can see a title that is being deleted. Re-seek after waiting.
    internal static string MatchLockedTitle(string label) => $$"""
        MATCH (title:{{label}} {id: $titleId})
        {{LockTitle}}
        WITH count(*) AS locked WHERE locked > 0
        MATCH (title:{{label}} {id: $titleId})
        """;

    private const string Filters = """
        WHERE ($title IS NULL OR toLower(title.title) CONTAINS $title)
          AND ($language IS NULL OR toLower(title.language) = $language)
          AND ($genreId IS NULL OR EXISTS { MATCH (title)-[:IN_GENRE]->(:Genre {id: $genreId}) })
        """;

    private const string RatingAverage = """
        CALL (title) {
            MATCH (title)<-[:RATES]-(rating:Rating)
            RETURN coalesce(round(avg(rating.score), 2, 'HALF_UP'), 0.0) AS averageRating
        }
        """;

    private const string Projection = """
        RETURN title, averageRating, COLLECT {
            MATCH (title)-[:IN_GENRE]->(genre:Genre)
            RETURN genre {.id, .name} ORDER BY genre.id
        } AS genres
        """;

    internal Task<PagedResult<T>> ListAsync<T>(string label, string numberProperty, PaginationQuery query,
        string? title, string? language, ushort? genreId, Func<Neo4jTitleRow, T> map, CancellationToken cancellationToken)
    {
        var sortBy = query.SortBy?.ToLowerInvariant();
        var byRating = sortBy == "averagerating";
        var direction = query.SortDescending ? "DESC" : "ASC";
        // Only fixed property names supplied by the movie and series services become Cypher identifiers.
        var order = sortBy switch
        {
            "title" => $"toLower(title.title) {direction}, title.id",
            "releasedate" => NullableOrder("releaseDate", direction),
            "averagerating" => $"averageRating {direction}, title.id",
            _ when sortBy == numberProperty => NullableOrder(numberProperty, direction),
            _ => $"title.id {direction}",
        };
        var skip = ((long)query.Page - 1) * query.PageSize;
        var parameters = new { title = FoldFilter(title), language = FoldFilter(language), genreId = (long?)genreId, skip, limit = query.PageSize };
        var match = $"MATCH (title:{label})\n{Filters}";
        return transactions.ReadAsync(async tx =>
        {
            var count = await tx.RunAsync($"{match}\nRETURN count(title) AS total", parameters);
            var total = checked((int)(await count.SingleAsync())["total"].As<long>());
            var result = new PagedResult<T> { Page = query.Page, PageSize = query.PageSize, TotalCount = total };
            if (skip < total)
            {
                // Aggregate the whole result only when ratings determine the page order.
                var cursor = await tx.RunAsync($"""
                    {match}
                    {(byRating ? RatingAverage : "")}
                    WITH title{(byRating ? ", averageRating" : "")}
                    ORDER BY {order} SKIP $skip LIMIT $limit
                    {(byRating ? "" : RatingAverage)}
                    {Projection}
                    ORDER BY {order}
                    """, parameters);
                result.Items = await cursor.ToListAsync(record => map(new Neo4jTitleRow(record)));
            }
            return result;
        }, cancellationToken);
    }

    internal Task<T?> FindAsync<T>(string label, uint id, Func<Neo4jTitleRow, T> map, CancellationToken cancellationToken) where T : class =>
        transactions.ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync($$"""
                MATCH (title:{{label}} {id: $id})
                {{RatingAverage}}
                {{Projection}}
                """, new { id = (long)id });
            return await cursor.FetchAsync() ? map(new Neo4jTitleRow(cursor.Current)) : null;
        }, cancellationToken);

    internal Task<T> CreateAsync<T>(string label, Dictionary<string, object?> fields, Func<Neo4jTitleRow, T> map, CancellationToken cancellationToken) =>
        transactions.WriteAsync(async tx =>
        {
            var cursor = await tx.RunAsync($$"""
                MATCH (sequence:IdSequence {name: $label})
                SET sequence.value = sequence.value + 1
                CREATE (title:{{label}} {id: sequence.value})
                SET title += $fields
                RETURN title, 0.0 AS averageRating, [] AS genres
                """, new { label, fields });
            return map(new Neo4jTitleRow(await cursor.SingleAsync()));
        }, cancellationToken);

    internal Task<bool> UpdateAsync(string label, uint id, Dictionary<string, object?> fields, CancellationToken cancellationToken) =>
        WriteFoundAsync($$"""
            {{MatchLockedTitle(label)}}
            SET title += $fields
            RETURN count(title) > 0 AS found
            """, new { titleId = (long)id, fields }, cancellationToken);

    internal Task<bool> DeleteAsync(string label, uint id, CancellationToken cancellationToken) =>
        WriteFoundAsync($$"""
            {{MatchLockedTitle(label)}}
            CALL (title) {
                MATCH (title)<-[:RATES]-(rating:Rating)
                OPTIONAL MATCH (rating)-[:HAS_REVIEW]->(review:Review)
                DETACH DELETE rating, review
            }
            CALL (title) {
                OPTIONAL MATCH (title)-[:HAS_REVIEW_SUMMARY]->(summary:ReviewSummary)
                DETACH DELETE summary
            }
            DETACH DELETE title
            RETURN count(*) > 0 AS found
            """, new { titleId = (long)id }, cancellationToken);

    private Task<bool> WriteFoundAsync(string query, object parameters, CancellationToken cancellationToken) =>
        transactions.WriteAsync(async tx =>
        {
            var cursor = await tx.RunAsync(query, parameters);
            return (await cursor.SingleAsync())["found"].As<bool>();
        }, cancellationToken);

    private static string NullableOrder(string property, string direction) =>
        $"(title.{property} IS NOT NULL) {direction}, title.{property} {direction}, title.id";

    private static string? FoldFilter(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.ToLowerInvariant();
}

internal readonly struct Neo4jTitleRow(IRecord record)
{
    private readonly IReadOnlyDictionary<string, object> _fields = record["title"].As<INode>().Properties;

    internal uint Id => checked((uint)_fields["id"].As<long>());
    internal string Title => _fields["title"].As<string>();
    internal DateOnly? ReleaseDate => _fields.GetValueOrDefault("releaseDate") is LocalDate date ? date.ToDateOnly() : null;
    internal string? Resume => (string?)_fields.GetValueOrDefault("resume");
    internal string? Language => (string?)_fields.GetValueOrDefault("language");
    internal string? AgeRating => (string?)_fields.GetValueOrDefault("ageRating");
    internal decimal AverageRating => (decimal)record["averageRating"].As<double>();
    internal ushort? Number(string property) => _fields.GetValueOrDefault(property) is long value ? checked((ushort)value) : null;
    internal List<GenreDto> Genres => record["genres"].As<List<IDictionary<string, object>>>().ConvertAll(genre => new GenreDto
    {
        Id = checked((ushort)genre["id"].As<long>()),
        Name = genre["name"].As<string>(),
    });
}
