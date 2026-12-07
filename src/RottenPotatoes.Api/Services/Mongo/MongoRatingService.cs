using MongoDB.Driver;
using MongoDB.Driver.Linq;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Ratings og reviews i MongoDB (collection "ratings"). Samme regler som de stored procedures i
/// MySQL (AddMovieRating/AddSeriesRating, UpdateRating, DeleteRating), og det, MySQL's triggers
/// gør, sker her i samme transaktion som ændringen:
///   - averageRating på filmen/serien genberegnes (AI_/AU_/AD_Ratings_Update...Average med
///     GetAverageMovieRating/GetAverageSeriesRating),
///   - aktiviteten logges i userActivities (..._LogUserActivity).
/// Reviewet er indlejret i sin rating, så rating og review er ét dokument.
/// </summary>
public class MongoRatingService : IRatingService
{
    private readonly IMongoCollection<RatingDocument> _ratings;
    private readonly IMongoCollection<MovieDocument> _movies;
    private readonly IMongoCollection<SeriesDocument> _series;
    private readonly IMongoCollection<UserDocument> _users;
    private readonly MongoIdGenerator _idGenerator;
    private readonly MongoUserActivityLog _activityLog;

    public MongoRatingService(IMongoDatabase database, MongoIdGenerator idGenerator, MongoUserActivityLog activityLog)
    {
        _ratings = database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        _movies = database.GetCollection<MovieDocument>(MongoCollections.Movies);
        _series = database.GetCollection<SeriesDocument>(MongoCollections.Series);
        _users = database.GetCollection<UserDocument>(MongoCollections.Users);
        _idGenerator = idGenerator;
        _activityLog = activityLog;
    }

    public Task<ServiceResult<RatingDto>> RateMovieAsync(ulong userId, uint movieId, decimal score, string? review, CancellationToken cancellationToken = default)
        => AddRatingAsync(userId, RatingTarget.Movie, movieId, score, review, cancellationToken);

    public Task<ServiceResult<RatingDto>> RateSeriesAsync(ulong userId, uint seriesId, decimal score, string? review, CancellationToken cancellationToken = default)
        => AddRatingAsync(userId, RatingTarget.Series, seriesId, score, review, cancellationToken);

    /// <summary>
    /// Man må kun skrive review på sin egen rating. Reviewet sættes med ét UpdateOne, der kun
    /// rammer ratingen, hvis den endnu ikke har et review (filteret Review == null). Et samtidigt
    /// review på samme rating ændrer derfor intet og giver Conflict, som UQ_Reviews_RatingId i MySQL.
    /// "Review" logges i samme transaktion.
    /// </summary>
    public async Task<ServiceResult<ReviewDto>> AddReviewAsync(ulong userId, ulong ratingId, string content, CancellationToken cancellationToken = default)
    {
        if (!TryGetDocumentId(ratingId, out var id))
        {
            return ServiceResult<ReviewDto>.NotFound();
        }

        using var session = await _ratings.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        return await session.WithTransactionAsync(async (transaction, ct) =>
        {
            var rating = await _ratings.Find(transaction, r => r.Id == id).FirstOrDefaultAsync(ct);

            if (rating is null)
            {
                return ServiceResult<ReviewDto>.NotFound();
            }

            if ((ulong)rating.UserId != userId)
            {
                return ServiceResult<ReviewDto>.Forbidden();
            }

            if (rating.Review is not null)
            {
                return ServiceResult<ReviewDto>.Conflict();
            }

            var review = await NewReviewAsync(content, ct);

            var result = await _ratings.UpdateOneAsync(
                transaction,
                r => r.Id == id && r.Review == null,
                Builders<RatingDocument>.Update.Set(r => r.Review, review),
                cancellationToken: ct);

            if (result.ModifiedCount == 0)
            {
                return ServiceResult<ReviewDto>.Conflict();
            }

            await _activityLog.LogAsync(transaction, rating.UserId, "Review", ct);

            return ServiceResult<ReviewDto>.Ok(ToDto(review, rating.Id));
        }, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Som proceduren UpdateRating: kun ejeren må rette scoren. Gennemsnittet genberegnes, og
    /// "RatingUpdated" logges, i samme transaktion (som AU-triggerne i MySQL).
    /// </summary>
    public async Task<ServiceStatus> UpdateRatingAsync(ulong userId, ulong ratingId, decimal score, CancellationToken cancellationToken = default)
    {
        if (!TryGetDocumentId(ratingId, out var id))
        {
            return ServiceStatus.NotFound;
        }

        using var session = await _ratings.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        return await session.WithTransactionAsync(async (transaction, ct) =>
        {
            var rating = await _ratings.Find(transaction, r => r.Id == id).FirstOrDefaultAsync(ct);

            if (rating is null)
            {
                return ServiceStatus.NotFound;
            }

            if ((ulong)rating.UserId != userId)
            {
                return ServiceStatus.Forbidden;
            }

            await _ratings.UpdateOneAsync(
                transaction,
                r => r.Id == id,
                Builders<RatingDocument>.Update.Set(r => r.Score, Round(score)),
                cancellationToken: ct);

            await UpdateAverageRatingAsync(transaction, rating.Target, ct);
            await _activityLog.LogAsync(transaction, rating.UserId, "RatingUpdated", ct);

            return ServiceStatus.Ok;
        }, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Som proceduren DeleteRating: ejeren eller en Admin må slette. Rollen læses i databasen,
    /// ikke fra tokenet, så en fjernet Admin-rolle virker straks. Reviewet forsvinder med, fordi
    /// det ligger i ratingen. Gennemsnittet genberegnes, og "RatingDeleted" logges på ratingens
    /// ejer, i samme transaktion (som AD-triggerne i MySQL).
    /// </summary>
    public async Task<ServiceStatus> DeleteRatingAsync(ulong userId, ulong ratingId, CancellationToken cancellationToken = default)
    {
        if (!TryGetDocumentId(ratingId, out var id))
        {
            return ServiceStatus.NotFound;
        }

        var documentUserId = checked((int)userId);

        using var session = await _ratings.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        return await session.WithTransactionAsync(async (transaction, ct) =>
        {
            var rating = await _ratings.Find(transaction, r => r.Id == id).FirstOrDefaultAsync(ct);

            if (rating is null)
            {
                return ServiceStatus.NotFound;
            }

            var role = await _users.Find(transaction, u => u.Id == documentUserId)
                .Project(u => u.Role)
                .FirstOrDefaultAsync(ct);

            if (role is null)
            {
                return ServiceStatus.NotFound;
            }

            if (rating.UserId != documentUserId && role != RoleNames.Admin)
            {
                return ServiceStatus.Forbidden;
            }

            await _ratings.DeleteOneAsync(transaction, r => r.Id == id, cancellationToken: ct);

            await UpdateAverageRatingAsync(transaction, rating.Target, ct);
            await _activityLog.LogAsync(transaction, rating.UserId, "RatingDeleted", ct);

            return ServiceStatus.Ok;
        }, cancellationToken: cancellationToken);
    }

    /// <summary>
    /// Én transaktion pr. rating:
    ///   1. Titlen og brugeren skal findes (NotFound), som i AddMovieRating/AddSeriesRating.
    ///   2. Brugeren må ikke have ratet titlen før (Conflict). To samtidige ratings kan begge nå
    ///      forbi tjekket; det unikke index ratings { userId, target } afviser den sidste
    ///      (duplicate key -> Conflict), som UQ_Ratings_User_Movie/Series i MySQL.
    ///   3. Ratingen indsættes med reviewet indlejret. Det er ét dokument, så de gemmes altid
    ///      sammen; MySQL skal bruge en transaktion over Ratings og Reviews for det samme.
    ///   4. Titlens averageRating genberegnes, og "Rating" (og evt. "Review") logges.
    /// Trin 4 skriver til titlens dokument, så to samtidige ratings af samme titel støder sammen
    /// (write conflict); WithTransactionAsync prøver den ene igen med et nyt øjebliksbillede. Det
    /// svarer til låsen (SELECT ... FOR UPDATE) i MySQL-procedurerne, og gennemsnittet bygger
    /// aldrig på et forældet billede af ratings.
    /// </summary>
    private async Task<ServiceResult<RatingDto>> AddRatingAsync(
        ulong userId,
        string targetType,
        uint targetId,
        decimal score,
        string? review,
        CancellationToken cancellationToken)
    {
        // Id'et kommer fra tokenet (ulong som i MySQL); i MongoDB er id'er int.
        var documentUserId = checked((int)userId);

        using var session = await _ratings.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        try
        {
            return await session.WithTransactionAsync(async (transaction, ct) =>
            {
                if (!await TargetExistsAsync(transaction, targetType, targetId, ct)
                    || !await _users.Find(transaction, u => u.Id == documentUserId).AnyAsync(ct))
                {
                    return ServiceResult<RatingDto>.NotFound();
                }

                var alreadyRated = await _ratings
                    .Find(transaction, r => r.UserId == documentUserId && r.Target.Type == targetType && r.Target.Id == targetId)
                    .AnyAsync(ct);

                if (alreadyRated)
                {
                    return ServiceResult<RatingDto>.Conflict();
                }

                var rating = new RatingDocument
                {
                    Id = await _idGenerator.NextIdAsync(MongoCounter.Ratings, ct),
                    UserId = documentUserId,
                    Target = new RatingTarget { Type = targetType, Id = (int)targetId },
                    Score = Round(score),
                    CreatedAt = DateTime.UtcNow,
                    Review = review is null ? null : await NewReviewAsync(review, ct),
                };

                await _ratings.InsertOneAsync(transaction, rating, cancellationToken: ct);

                await UpdateAverageRatingAsync(transaction, rating.Target, ct);
                await _activityLog.LogAsync(transaction, documentUserId, "Rating", ct);

                if (rating.Review is not null)
                {
                    await _activityLog.LogAsync(transaction, documentUserId, "Review", ct);
                }

                return ServiceResult<RatingDto>.Ok(ToDto(rating));
            }, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return ServiceResult<RatingDto>.Conflict();
        }
    }

    /// <summary>
    /// Svarer til functionerne GetAverageMovieRating/GetAverageSeriesRating: gennemsnittet af
    /// titlens ratings med to decimaler, 0.00 hvis der ingen er. En aggregation pipeline
    /// ($match, $group med $avg, $round), læst i transaktionen, så den ser ændringen selv.
    /// </summary>
    private async Task<decimal> GetAverageRatingAsync(IClientSessionHandle transaction, RatingTarget target, CancellationToken cancellationToken)
    {
        var average = await _ratings.AsQueryable(transaction)
            .Where(r => r.Target.Type == target.Type && r.Target.Id == target.Id)
            .GroupBy(r => r.Target.Id)
            .Select(g => (decimal?)Math.Round(g.Average(r => r.Score), 2))
            .FirstOrDefaultAsync(cancellationToken);

        return average ?? 0.00m;
    }

    /// <summary>
    /// Svarer til triggerne AI_/AU_/AD_Ratings_UpdateMovieAverage og ..._UpdateSeriesAverage:
    /// gemmer titlens nye gennemsnit. UpdatedAt sættes også, som MySQL gør
    /// (ON UPDATE CURRENT_TIMESTAMP), når triggeren opdaterer rækken.
    /// </summary>
    private async Task UpdateAverageRatingAsync(IClientSessionHandle transaction, RatingTarget target, CancellationToken cancellationToken)
    {
        var average = await GetAverageRatingAsync(transaction, target, cancellationToken);
        var now = DateTime.UtcNow;

        if (target.Type == RatingTarget.Movie)
        {
            await _movies.UpdateOneAsync(
                transaction,
                m => m.Id == target.Id,
                Builders<MovieDocument>.Update.Set(m => m.AverageRating, average).Set(m => m.UpdatedAt, now),
                cancellationToken: cancellationToken);
        }
        else
        {
            await _series.UpdateOneAsync(
                transaction,
                s => s.Id == target.Id,
                Builders<SeriesDocument>.Update.Set(s => s.AverageRating, average).Set(s => s.UpdatedAt, now),
                cancellationToken: cancellationToken);
        }
    }

    private async Task<bool> TargetExistsAsync(IClientSessionHandle transaction, string targetType, uint targetId, CancellationToken cancellationToken)
        => targetType == RatingTarget.Movie
            ? await _movies.Find(transaction, m => m.Id == targetId).AnyAsync(cancellationToken)
            : await _series.Find(transaction, s => s.Id == targetId).AnyAsync(cancellationToken);

    private async Task<EmbeddedReview> NewReviewAsync(string content, CancellationToken cancellationToken) => new()
    {
        Id = await _idGenerator.NextIdAsync(MongoCounter.Reviews, cancellationToken),
        Content = content.Trim(),
        CreatedAt = DateTime.UtcNow,
    };

    /// <summary>Id'er i MongoDB er int. Et større id fra URL'en kan ikke findes.</summary>
    private static bool TryGetDocumentId(ulong id, out int documentId)
    {
        documentId = id <= int.MaxValue ? (int)id : 0;
        return id <= int.MaxValue;
    }

    private static RatingDto ToDto(RatingDocument r) => new()
    {
        Id = (ulong)r.Id,
        UserId = (ulong)r.UserId,
        MovieId = r.Target.Type == RatingTarget.Movie ? (uint)r.Target.Id : null,
        SeriesId = r.Target.Type == RatingTarget.Series ? (uint)r.Target.Id : null,
        Score = r.Score,
        CreatedAt = r.CreatedAt,
        Review = r.Review is null ? null : ToDto(r.Review, r.Id),
    };

    private static ReviewDto ToDto(EmbeddedReview review, int ratingId) => new()
    {
        Id = (ulong)review.Id,
        RatingId = (ulong)ratingId,
        Content = review.Content,
        CreatedAt = review.CreatedAt,
    };

    /// <summary>Scoren gemmes med én decimal, som Ratings.Score (decimal(3,1)) i MySQL.</summary>
    private static decimal Round(decimal score) => Math.Round(score, 1, MidpointRounding.AwayFromZero);
}
