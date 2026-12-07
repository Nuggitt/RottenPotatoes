using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Interfaces;

/// <summary>
/// Ratings og reviews fra den indloggede bruger. Fælles kontrakt for MySqlRatingService og
/// MongoRatingService. En rating og et eventuelt review gemmes altid sammen eller slet ikke.
/// </summary>
public interface IRatingService
{
    /// <summary>
    /// Rating (og evt. review, ellers null) i én transaktion.
    /// NotFound: filmen findes ikke. Conflict: brugeren har allerede ratet filmen.
    /// </summary>
    Task<ServiceResult<RatingDto>> RateMovieAsync(ulong userId, uint movieId, decimal score, string? review, CancellationToken cancellationToken = default);

    /// <summary>
    /// Rating (og evt. review, ellers null) i én transaktion.
    /// NotFound: serien findes ikke. Conflict: brugeren har allerede ratet serien.
    /// </summary>
    Task<ServiceResult<RatingDto>> RateSeriesAsync(ulong userId, uint seriesId, decimal score, string? review, CancellationToken cancellationToken = default);

    /// <summary>NotFound: ratingen findes ikke. Forbidden: ikke brugerens egen rating. Conflict: har allerede et review.</summary>
    Task<ServiceResult<ReviewDto>> AddReviewAsync(ulong userId, ulong ratingId, string content, CancellationToken cancellationToken = default);
}
