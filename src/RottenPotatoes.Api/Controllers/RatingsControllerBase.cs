using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers;

/// <summary>
/// Ratings og reviews, skrevet én gang for alle databaser. Kræver login (User eller Admin);
/// brugeren tages fra tokenet. Hver database har en lille controller, der arver herfra og sætter
/// route (api/mysql eller api/mongodb) og IRatingService.
/// </summary>
[ApiController]
[Authorize]
public abstract class RatingsControllerBase : ControllerBase
{
    private readonly IRatingService _ratingService;

    protected RatingsControllerBase(IRatingService ratingService)
    {
        _ratingService = ratingService;
    }

    /// <summary>Giver en film en rating (0–10) og evt. et review i samme transaktion. Én rating pr. bruger pr. film.</summary>
    [HttpPost("movies/{movieId}/ratings")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RatingDto>> RateMovie(uint movieId, CreateRatingDto dto, CancellationToken cancellationToken)
        => ToActionResult(await _ratingService.RateMovieAsync(User.GetUserId(), movieId, dto.Score, dto.Review, cancellationToken),
            conflictTitle: "Du har allerede ratet denne film.");

    /// <summary>Giver en serie en rating (0–10) og evt. et review i samme transaktion. Én rating pr. bruger pr. serie.</summary>
    [HttpPost("series/{seriesId}/ratings")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RatingDto>> RateSeries(uint seriesId, CreateRatingDto dto, CancellationToken cancellationToken)
        => ToActionResult(await _ratingService.RateSeriesAsync(User.GetUserId(), seriesId, dto.Score, dto.Review, cancellationToken),
            conflictTitle: "Du har allerede ratet denne serie.");

    /// <summary>Skriver et review på din egen rating. Ét review pr. rating.</summary>
    [HttpPost("ratings/{ratingId}/review")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ReviewDto>> AddReview(ulong ratingId, CreateReviewDto dto, CancellationToken cancellationToken)
        => ToActionResult(await _ratingService.AddReviewAsync(User.GetUserId(), ratingId, dto.Content, cancellationToken),
            conflictTitle: "Ratingen har allerede et review.");

    /// <summary>Retter scoren (0–10) på din egen rating. Gennemsnittet genberegnes.</summary>
    [HttpPut("ratings/{ratingId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateRating(ulong ratingId, UpdateRatingDto dto, CancellationToken cancellationToken)
        => ToNoContentResult(await _ratingService.UpdateRatingAsync(User.GetUserId(), ratingId, dto.Score, cancellationToken));

    /// <summary>
    /// Sletter din egen rating og dens review. Admin må slette alle ratings (moderation).
    /// Gennemsnittet genberegnes.
    /// </summary>
    [HttpDelete("ratings/{ratingId}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteRating(ulong ratingId, CancellationToken cancellationToken)
        => ToNoContentResult(await _ratingService.DeleteRatingAsync(User.GetUserId(), ratingId, cancellationToken));

    /// <summary>Oversætter et ServiceResult til HTTP: Ok -> 201 med body, ellers 404, 403 eller 409 med conflictTitle.</summary>
    private ActionResult<T> ToActionResult<T>(ServiceResult<T> result, string conflictTitle) => result.Status switch
    {
        ServiceStatus.Ok => StatusCode(StatusCodes.Status201Created, result.Value),
        ServiceStatus.NotFound => NotFound(),
        ServiceStatus.Forbidden => Forbid(),
        ServiceStatus.Conflict => Problem(statusCode: StatusCodes.Status409Conflict, title: conflictTitle),
        _ => throw new InvalidOperationException($"Ukendt status: {result.Status}"),
    };

    /// <summary>Oversætter udfaldet af en ændring uden svar-body: Ok -> 204, ellers 404 eller 403.</summary>
    private IActionResult ToNoContentResult(ServiceStatus status) => status switch
    {
        ServiceStatus.Ok => NoContent(),
        ServiceStatus.NotFound => NotFound(),
        ServiceStatus.Forbidden => Forbid(),
        _ => throw new InvalidOperationException($"Ukendt status: {status}"),
    };
}
