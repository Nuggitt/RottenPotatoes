using System.Globalization;
using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services.Ai;

namespace RottenPotatoes.Api.Services.Neo4j;

/// <summary>
/// AI-resuméer af anmeldelser i Neo4j: (Movie)-[:HAS_REVIEW_SUMMARY]->(ReviewSummary).
/// Højst ét resumé pr. film: det skrives med MERGE, mens filmen er låst. Neo4jTitleStore sletter
/// resuméet sammen med filmen.
/// </summary>
public sealed class Neo4jMovieReviewSummaryService(Neo4jTransactions transactions, ReviewSummaryGenerator generator)
    : IMovieReviewSummaryService
{
    public Task<MovieReviewSummaryDto?> GetAsync(uint movieId, CancellationToken cancellationToken = default) =>
        transactions.ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync("""
                MATCH (:Movie {id: $movieId})-[:HAS_REVIEW_SUMMARY]->(summary:ReviewSummary)
                RETURN summary
                LIMIT 1
                """, new { movieId = (long)movieId });
            return await cursor.FetchAsync() ? ToDto(movieId, cursor.Current["summary"].As<INode>()) : null;
        }, cancellationToken);

    public async Task<ServiceResult<MovieReviewSummaryDto>> GenerateAsync(uint movieId, CancellationToken cancellationToken = default)
    {
        if (!generator.Enabled)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        var movie = await transactions.ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync("""
                MATCH (movie:Movie {id: $movieId})
                CALL (movie) {
                    MATCH (movie)<-[:RATES]-(rating:Rating)
                    RETURN count(rating) AS ratingCount, coalesce(round(avg(rating.score), 2, 'HALF_UP'), 0.0) AS averageRating
                }
                RETURN movie.title AS title, ratingCount, averageRating, COLLECT {
                    MATCH (movie)<-[:RATES]-(rating:Rating)-[:HAS_REVIEW]->(review:Review)
                    RETURN {score: rating.score, content: review.content}
                    ORDER BY review.createdAt DESC, review.id DESC
                    LIMIT $maxReviews
                } AS reviews
                """, new { movieId = (long)movieId, maxReviews = ReviewSummaryGenerator.MaxReviews });
            if (!await cursor.FetchAsync())
            {
                return null;
            }

            var record = cursor.Current;
            return new MovieSource(
                record["title"].As<string>(),
                record["ratingCount"].As<long>(),
                (decimal)record["averageRating"].As<double>(),
                record["reviews"].As<List<IDictionary<string, object>>>()
                    .Select(r => new ReviewForSummary((decimal)r["score"].As<double>(), r["content"].As<string>()))
                    .ToList());
        }, cancellationToken);
        if (movie is null)
        {
            return ServiceResult<MovieReviewSummaryDto>.NotFound();
        }
        if (movie.Reviews.Count == 0)
        {
            return ServiceResult<MovieReviewSummaryDto>.Conflict();
        }

        var summary = await generator.GenerateAsync(movieId, movie.Title, movie.RatingCount, movie.AverageRating, movie.Reviews, cancellationToken);
        if (summary is null)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        // Låsen på filmen gør MERGE sikker ved samtidige genereringer, og en film, der er slettet
        // imens, giver found = false.
        var found = await transactions.WriteAsync(async tx =>
        {
            var cursor = await tx.RunAsync($$"""
                {{Neo4jTitleStore.MatchLockedTitle(Neo4jTitleStore.Movie)}}
                MERGE (title)-[:HAS_REVIEW_SUMMARY]->(summary:ReviewSummary)
                SET summary.summary = $summary, summary.praise = $praise, summary.criticism = $criticism,
                    summary.reviewCount = $reviewCount, summary.model = $model, summary.generatedAt = datetime($generatedAt)
                RETURN count(*) > 0 AS found
                """, new
            {
                titleId = (long)movieId,
                summary = summary.Summary,
                praise = summary.Praise,
                criticism = summary.Criticism,
                reviewCount = (long)summary.ReviewCount,
                model = summary.Model,
                generatedAt = summary.GeneratedAt.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            });
            return (await cursor.SingleAsync())["found"].As<bool>();
        }, cancellationToken);

        return found ? ServiceResult<MovieReviewSummaryDto>.Ok(summary) : ServiceResult<MovieReviewSummaryDto>.NotFound();
    }

    private static MovieReviewSummaryDto ToDto(uint movieId, INode node) => new()
    {
        MovieId = movieId,
        Summary = node["summary"].As<string>(),
        Praise = node["praise"].As<string>(),
        Criticism = node["criticism"].As<string>(),
        ReviewCount = checked((uint)node["reviewCount"].As<long>()),
        Model = node["model"].As<string>(),
        GeneratedAt = node["generatedAt"].As<ZonedDateTime>().ToDateTimeOffset().UtcDateTime,
    };

    private sealed record MovieSource(string Title, long RatingCount, decimal AverageRating, List<ReviewForSummary> Reviews);
}
