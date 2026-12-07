using System.Globalization;
using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jMovieService(IDriver driver, IConfiguration configuration) : IMovieService
{
    private readonly string _database = configuration["Neo4j:Database"] ?? "neo4j";

    private const string FilteredMovies = """
        MATCH (movie:Movie)
        WHERE ($title IS NULL OR toLower(movie.title) CONTAINS $title)
          AND ($language IS NULL OR toLower(movie.language) = $language)
          AND ($genreId IS NULL OR EXISTS { MATCH (movie)-[:IN_GENRE]->(:Genre {id: $genreId}) })
        """;

    private const string RatingAverage = """
        CALL (movie) {
            MATCH (movie)<-[:RATES]-(rating:Rating)
            RETURN coalesce(round(avg(rating.score), 2, 'HALF_UP'), 0.0) AS averageRating
        }
        """;

    private const string MovieProjection = """
        RETURN movie.id AS id, movie.title AS title, movie.duration AS duration,
               toString(movie.releaseDate) AS releaseDate, movie.resume AS resume,
               movie.language AS language, movie.ageRating AS ageRating, averageRating,
               COLLECT {
                   MATCH (movie)-[:IN_GENRE]->(genre:Genre)
                   RETURN genre {.id, .name} ORDER BY genre.id
               } AS genres
        """;

    private const string EditableProperties = """
        SET movie += {title: $title, duration: $duration, releaseDate: date($releaseDate),
                      resume: $resume, language: $language, ageRating: $ageRating}
        """;

    public Task<PagedResult<MovieDto>> GetMoviesAsync(MovieQuery query, CancellationToken cancellationToken = default)
    {
        var sortBy = query.SortBy?.ToLowerInvariant();
        var byRating = sortBy == "averagerating";
        var direction = query.SortDescending ? "DESC" : "ASC";
        // Cypher identifiers can't be parameters. Only fixed expressions enter the query text.
        var order = sortBy switch
        {
            "title" => $"toLower(movie.title) {direction}, movie.id",
            "releasedate" => $"(movie.releaseDate IS NOT NULL) {direction}, movie.releaseDate {direction}, movie.id",
            "duration" => $"(movie.duration IS NOT NULL) {direction}, movie.duration {direction}, movie.id",
            "averagerating" => $"averageRating {direction}, movie.id",
            _ => $"movie.id {direction}",
        };
        var skip = ((long)query.Page - 1) * query.PageSize;
        var parameters = new
        {
            title = FoldFilter(query.Title),
            language = FoldFilter(query.Language),
            genreId = (long?)query.GenreId,
            skip,
            limit = query.PageSize,
        };

        return ReadAsync(async tx =>
        {
            var count = await tx.RunAsync($"{FilteredMovies}\nRETURN count(movie) AS total", parameters);
            var total = checked((int)(await count.SingleAsync())["total"].As<long>());
            var result = new PagedResult<MovieDto> { Page = query.Page, PageSize = query.PageSize, TotalCount = total };
            if (skip < total)
            {
                // Only compute ratings for the whole candidate set when they're the sort key.
                var movies = await tx.RunAsync($"""
                    {FilteredMovies}
                    {(byRating ? RatingAverage : "")}
                    WITH movie{(byRating ? ", averageRating" : "")}
                    ORDER BY {order} SKIP $skip LIMIT $limit
                    {(byRating ? "" : RatingAverage)}
                    {MovieProjection}
                    ORDER BY {order}
                    """, parameters);
                result.Items = await movies.ToListAsync(ToMovie);
            }
            return result;
        }, cancellationToken);
    }

    public Task<MovieDto?> GetMovieByIdAsync(uint id, CancellationToken cancellationToken = default) =>
        ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync($$"""
                MATCH (movie:Movie {id: $id})
                {{RatingAverage}}
                {{MovieProjection}}
                """, new { id = (long)id });
            return await cursor.FetchAsync() ? ToMovie(cursor.Current) : null;
        }, cancellationToken);

    public Task<List<TopRatedMovieDto>> GetTopRatedMoviesAsync(int limit, CancellationToken cancellationToken = default) =>
        ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync("""
                MATCH (movie:Movie)<-[:RATES]-(rating:Rating)
                WITH movie, round(avg(rating.score), 2, 'HALF_UP') AS averageRating, count(*) AS numberOfRatings
                RETURN movie.id AS id, movie.title AS title, averageRating, numberOfRatings
                ORDER BY averageRating DESC, numberOfRatings DESC, id LIMIT $limit
                """, new { limit });
            return await cursor.ToListAsync(record => new TopRatedMovieDto
            {
                MovieId = ReadId(record),
                Title = record["title"].As<string>(),
                AverageRating = ReadAverage(record),
                NumberOfRatings = record["numberOfRatings"].As<long>(),
            });
        }, cancellationToken);

    public async Task<MovieDto> CreateMovieAsync(CreateMovieDto dto, CancellationToken cancellationToken = default)
    {
        // Neo4j locks the sequence for the read-and-increment; the new ID and movie commit together.
        var id = await WriteAsync($$"""
            MATCH (sequence:IdSequence {name: 'Movie'})
            SET sequence.value = sequence.value + 1
            CREATE (movie:Movie {id: sequence.value})
            {{EditableProperties}}
            RETURN movie.id AS id
            """, MovieParameters(dto), ReadId, cancellationToken);
        return new MovieDto
        {
            Id = id,
            Title = dto.Title,
            Duration = dto.Duration,
            ReleaseDate = dto.ReleaseDate,
            Resume = dto.Resume,
            Language = dto.Language,
            AgeRating = dto.AgeRating,
        };
    }

    public Task<bool> UpdateMovieAsync(uint id, UpdateMovieDto dto, CancellationToken cancellationToken = default) =>
        WriteAsync($$"""
            MATCH (movie:Movie {id: $id})
            {{EditableProperties}}
            RETURN count(movie) > 0 AS found
            """, MovieParameters(dto, id), WasFound, cancellationToken);

    public Task<bool> DeleteMovieAsync(uint id, CancellationToken cancellationToken = default) =>
        WriteAsync("""
            MATCH (movie:Movie {id: $id})
            CALL (movie) {
                MATCH (movie)<-[:RATES]-(rating:Rating)
                OPTIONAL MATCH (rating)-[:HAS_REVIEW]->(review:Review)
                DETACH DELETE rating, review
            }
            DETACH DELETE movie
            RETURN count(*) > 0 AS found
            """, new { id = (long)id }, WasFound, cancellationToken);

    private async Task<T> ReadAsync<T>(Func<IAsyncQueryRunner, Task<T>> read, CancellationToken cancellationToken)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        return await session.ExecuteReadAsync(tx =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return read(tx);
        });
    }

    private async Task<T> WriteAsync<T>(string query, object parameters, Func<IRecord, T> map, CancellationToken cancellationToken)
    {
        await using var session = driver.AsyncSession(options => options.WithDatabase(_database));
        return await session.ExecuteWriteAsync(async tx =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var cursor = await tx.RunAsync(query, parameters);
            return map(await cursor.SingleAsync());
        });
    }

    private static object MovieParameters(CreateMovieDto dto, uint? id = null) => new
    {
        id = (long?)id,
        title = dto.Title,
        duration = (long?)dto.Duration,
        releaseDate = dto.ReleaseDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        resume = dto.Resume,
        language = dto.Language,
        ageRating = dto.AgeRating,
    };

    private static MovieDto ToMovie(IRecord record) => new()
    {
        Id = ReadId(record),
        Title = record["title"].As<string>(),
        Duration = record["duration"] is long duration ? checked((ushort)duration) : null,
        ReleaseDate = record["releaseDate"] is string releaseDate
            ? DateOnly.ParseExact(releaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture) : null,
        Resume = (string?)record["resume"],
        Language = (string?)record["language"],
        AgeRating = (string?)record["ageRating"],
        AverageRating = ReadAverage(record),
        Genres = record["genres"].As<List<IDictionary<string, object>>>().ConvertAll(genre => new GenreDto
        {
            Id = checked((ushort)genre["id"].As<long>()),
            Name = genre["name"].As<string>(),
        }),
    };

    private static uint ReadId(IRecord record) => checked((uint)record["id"].As<long>());
    private static decimal ReadAverage(IRecord record) => (decimal)record["averageRating"].As<double>();
    private static bool WasFound(IRecord record) => record["found"].As<bool>();
    private static string? FoldFilter(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.ToLowerInvariant();
}
