using MongoDB.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Ratings og reviews i MongoDB (collection "ratings"). Samme regler som de stored procedures
/// AddMovieRating/AddSeriesRating i MySQL: titlen og brugeren skal findes, og en bruger må kun
/// rate en titel én gang. Reviewet er indlejret i sin rating, så rating og review er ét dokument.
/// </summary>
public class MongoRatingService : IRatingService
{
    private readonly IMongoCollection<RatingDocument> _ratings;
    private readonly IMongoCollection<MovieDocument> _movies;
    private readonly IMongoCollection<SeriesDocument> _series;
    private readonly IMongoCollection<UserDocument> _users;
    private readonly MongoIdGenerator _idGenerator;

    public MongoRatingService(IMongoDatabase database, MongoIdGenerator idGenerator)
    {
        _ratings = database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        _movies = database.GetCollection<MovieDocument>(MongoCollections.Movies);
        _series = database.GetCollection<SeriesDocument>(MongoCollections.Series);
        _users = database.GetCollection<UserDocument>(MongoCollections.Users);
        _idGenerator = idGenerator;
    }

    public Task<ServiceResult<RatingDto>> RateMovieAsync(ulong userId, uint movieId, decimal score, string? review, CancellationToken cancellationToken = default)
        => AddRatingAsync(userId, RatingTarget.Movie, movieId, score, review, cancellationToken);

    public Task<ServiceResult<RatingDto>> RateSeriesAsync(ulong userId, uint seriesId, decimal score, string? review, CancellationToken cancellationToken = default)
        => AddRatingAsync(userId, RatingTarget.Series, seriesId, score, review, cancellationToken);

    /// <summary>
    /// Man må kun skrive review på sin egen rating. Reviewet sættes med ét UpdateOne, der kun
    /// rammer ratingen, hvis den endnu ikke har et review (filteret Review == null). Et samtidigt
    /// review på samme rating ændrer derfor intet og giver Conflict, som UQ_Reviews_RatingId i MySQL.
    /// </summary>
    public async Task<ServiceResult<ReviewDto>> AddReviewAsync(ulong userId, ulong ratingId, string content, CancellationToken cancellationToken = default)
    {
        // Id'er i MongoDB er int. Et større id fra URL'en kan ikke findes.
        if (ratingId > int.MaxValue)
        {
            return ServiceResult<ReviewDto>.NotFound();
        }

        var id = (int)ratingId;
        var rating = await _ratings.Find(r => r.Id == id).FirstOrDefaultAsync(cancellationToken);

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

        var review = await NewReviewAsync(content, cancellationToken);

        var result = await _ratings.UpdateOneAsync(
            r => r.Id == id && r.Review == null,
            Builders<RatingDocument>.Update.Set(r => r.Review, review),
            cancellationToken: cancellationToken);

        if (result.ModifiedCount == 0)
        {
            return ServiceResult<ReviewDto>.Conflict();
        }

        return ServiceResult<ReviewDto>.Ok(ToDto(review, rating.Id));
    }

    /// <summary>
    /// Én transaktion pr. rating:
    ///   1. Titlen og brugeren skal findes (NotFound), som i AddMovieRating/AddSeriesRating.
    ///   2. Brugeren må ikke have ratet titlen før (Conflict). To samtidige ratings kan begge nå
    ///      forbi tjekket; det unikke index ratings { userId, target } afviser den sidste
    ///      (duplicate key -> Conflict), som UQ_Ratings_User_Movie/Series i MySQL.
    ///   3. Ratingen indsættes med reviewet indlejret. Det er ét dokument, så de gemmes altid
    ///      sammen; MySQL skal bruge en transaktion over Ratings og Reviews for det samme.
    /// Transaktionen giver ét konsistent øjebliksbillede af titel, bruger og ratings for tjekkene.
    /// WithTransactionAsync committer og prøver igen ved midlertidige fejl.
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

                return ServiceResult<RatingDto>.Ok(ToDto(rating));
            }, cancellationToken: cancellationToken);
        }
        catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return ServiceResult<RatingDto>.Conflict();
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
