using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jRatingService(Neo4jTransactions transactions) : IRatingService
{
    public Task<ServiceResult<RatingDto>> RateMovieAsync(ulong userId, uint movieId, decimal score, string? review, CancellationToken cancellationToken = default) =>
        AddRatingAsync(userId, Neo4jTitleStore.Movie, movieId, score, review, cancellationToken);

    public Task<ServiceResult<RatingDto>> RateSeriesAsync(ulong userId, uint seriesId, decimal score, string? review, CancellationToken cancellationToken = default) =>
        AddRatingAsync(userId, Neo4jTitleStore.Series, seriesId, score, review, cancellationToken);

    public Task<ServiceResult<ReviewDto>> AddReviewAsync(ulong userId, ulong ratingId, string content, CancellationToken cancellationToken = default)
    {
        if (ratingId > long.MaxValue)
        {
            return Task.FromResult(ServiceResult<ReviewDto>.NotFound());
        }

        return transactions.WriteAsync(async tx =>
        {
            var id = (long)ratingId;
            var rating = await LockRatingAsync(tx, id, includeReview: true);
            if (rating is null)
            {
                return ServiceResult<ReviewDto>.NotFound();
            }
            if ((ulong)rating.Value.OwnerId != userId)
            {
                return ServiceResult<ReviewDto>.Forbidden();
            }
            if (rating.Value.HasReview)
            {
                return ServiceResult<ReviewDto>.Conflict();
            }

            var review = await CreateReviewAsync(tx, id, content);
            await Neo4jActivityLog.AppendAsync(tx, rating.Value.OwnerId, "Review");
            return ServiceResult<ReviewDto>.Ok(review);
        }, cancellationToken);
    }

    public Task<ServiceStatus> UpdateRatingAsync(ulong userId, ulong ratingId, decimal score, CancellationToken cancellationToken = default)
    {
        if (ratingId > long.MaxValue)
        {
            return Task.FromResult(ServiceStatus.NotFound);
        }
        var rounded = Round(score);

        return transactions.WriteAsync(async tx =>
        {
            var id = (long)ratingId;
            var rating = await LockRatingAsync(tx, id);
            if (rating is null)
            {
                return ServiceStatus.NotFound;
            }
            if ((ulong)rating.Value.OwnerId != userId)
            {
                return ServiceStatus.Forbidden;
            }

            var cursor = await tx.RunAsync("MATCH (rating:Rating {id: $id}) SET rating.score = $score",
                new { id, score = (double)rounded });
            await cursor.ConsumeAsync();
            await Neo4jActivityLog.AppendAsync(tx, rating.Value.OwnerId, "RatingUpdated");
            return ServiceStatus.Ok;
        }, cancellationToken);
    }

    public Task<ServiceStatus> DeleteRatingAsync(ulong userId, ulong ratingId, CancellationToken cancellationToken = default)
    {
        if (ratingId > long.MaxValue)
        {
            return Task.FromResult(ServiceStatus.NotFound);
        }

        return transactions.WriteAsync(async tx =>
        {
            var id = (long)ratingId;
            var rating = await LockRatingAsync(tx, id);
            if (rating is null)
            {
                return ServiceStatus.NotFound;
            }
            if ((ulong)rating.Value.OwnerId != userId)
            {
                // Moderation depends on the role in the database, not the role at token issuance.
                var actor = await tx.RunAsync("MATCH (user:User {id: $id}) RETURN user.role AS role",
                    new { id = checked((long)userId) });
                if (!await actor.FetchAsync())
                {
                    return ServiceStatus.NotFound;
                }
                if (actor.Current["role"].As<string>() != RoleNames.Admin)
                {
                    return ServiceStatus.Forbidden;
                }
            }

            var cursor = await tx.RunAsync("""
                MATCH (rating:Rating {id: $id})
                OPTIONAL MATCH (rating)-[:HAS_REVIEW]->(review:Review)
                DETACH DELETE rating, review
                """, new { id });
            await cursor.ConsumeAsync();
            await Neo4jActivityLog.AppendAsync(tx, rating.Value.OwnerId, "RatingDeleted");
            return ServiceStatus.Ok;
        }, cancellationToken);
    }

    private Task<ServiceResult<RatingDto>> AddRatingAsync(ulong userId, string label, uint titleId, decimal score, string? review,
        CancellationToken cancellationToken)
    {
        var rounded = Round(score);
        var parameters = new { userId = checked((long)userId), titleId = (long)titleId, score = (double)rounded };
        return transactions.WriteAsync(async tx =>
        {
            var existing = await tx.RunAsync($$"""
                {{Neo4jTitleStore.MatchLockedTitle(label)}}
                MATCH (user:User {id: $userId})
                RETURN EXISTS { MATCH (user)-[:GAVE]->(:Rating)-[:RATES]->(title) } AS duplicate
                """, parameters);
            if (!await existing.FetchAsync())
            {
                return ServiceResult<RatingDto>.NotFound();
            }
            if (existing.Current["duplicate"].As<bool>())
            {
                return ServiceResult<RatingDto>.Conflict();
            }

            var cursor = await tx.RunAsync($$"""
                MATCH (user:User {id: $userId}), (title:{{label}} {id: $titleId}), (sequence:IdSequence {name: 'Rating'})
                SET sequence.value = sequence.value + 1
                CREATE (user)-[:GAVE]->(rating:Rating {id: sequence.value, score: $score,
                    createdAt: datetime.fromEpochMillis(timestamp())})-[:RATES]->(title)
                RETURN rating.id AS id, rating.createdAt AS createdAt
                """, parameters);
            var row = await cursor.SingleAsync();
            var id = row["id"].As<long>();
            var reviewDto = review is null ? null : await CreateReviewAsync(tx, id, review);
            await Neo4jActivityLog.AppendAsync(tx, parameters.userId, reviewDto is null ? ["Rating"] : ["Rating", "Review"]);
            return ServiceResult<RatingDto>.Ok(new RatingDto
            {
                Id = checked((ulong)id),
                UserId = userId,
                MovieId = label == Neo4jTitleStore.Movie ? titleId : null,
                SeriesId = label == Neo4jTitleStore.Series ? titleId : null,
                Score = rounded,
                CreatedAt = ReadCreatedAt(row),
                Review = reviewDto,
            });
        }, cancellationToken);
    }

    // Match again after taking the same parent lock as title deletion and rating creation.
    private static async Task<LockedRating?> LockRatingAsync(IAsyncQueryRunner tx, long id, bool includeReview = false)
    {
        var reviewProjection = includeReview ? ", EXISTS { MATCH (rating)-[:HAS_REVIEW]->(:Review) } AS hasReview" : "";
        var cursor = await tx.RunAsync($$"""
            MATCH (:Rating {id: $id})-[:RATES]->(title)
            {{Neo4jTitleStore.LockTitle}}
            WITH title
            MATCH (owner:User)-[:GAVE]->(rating:Rating {id: $id})-[:RATES]->(title)
            RETURN owner.id AS ownerId{{reviewProjection}}
            """, new { id });
        if (!await cursor.FetchAsync())
        {
            return null;
        }
        var row = cursor.Current;
        return new LockedRating(row["ownerId"].As<long>(), includeReview && row["hasReview"].As<bool>());
    }

    private static async Task<ReviewDto> CreateReviewAsync(IAsyncQueryRunner tx, long ratingId, string content)
    {
        var cursor = await tx.RunAsync("""
            MATCH (rating:Rating {id: $ratingId}), (sequence:IdSequence {name: 'Review'})
            SET sequence.value = sequence.value + 1
            CREATE (rating)-[:HAS_REVIEW]->(review:Review {id: sequence.value, content: $content,
                createdAt: datetime.fromEpochMillis(timestamp())})
            RETURN review.id AS id, review.content AS content, review.createdAt AS createdAt
            """, new { ratingId, content = content.Trim() });
        var row = await cursor.SingleAsync();
        return new ReviewDto
        {
            Id = checked((ulong)row["id"].As<long>()),
            RatingId = checked((ulong)ratingId),
            Content = row["content"].As<string>(),
            CreatedAt = ReadCreatedAt(row),
        };
    }

    private static decimal Round(decimal score) => Math.Round(score, 1, MidpointRounding.AwayFromZero);
    private static DateTime ReadCreatedAt(IRecord row) => row["createdAt"].As<ZonedDateTime>().ToDateTimeOffset().UtcDateTime;
    private readonly record struct LockedRating(long OwnerId, bool HasReview);
}
