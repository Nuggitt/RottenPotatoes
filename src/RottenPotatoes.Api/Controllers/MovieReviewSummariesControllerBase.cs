using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Controllers;

/// <summary>
/// AI-berigelse: resumé af en films anmeldelser. GET læser det gemte resumé uden at kalde AI;
/// POST genererer et nyt med Ollama og gemmer det. Hver database har en lille controller, der arver herfra.
/// </summary>
[ApiController]
public abstract class MovieReviewSummariesControllerBase(IMovieReviewSummaryService summaries) : ControllerBase
{
    /// <summary>Henter filmens gemte AI-resumé. 404, hvis der ikke er genereret et.</summary>
    [HttpGet("{id}/review-summary")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieReviewSummaryDto>> GetReviewSummary(uint id, CancellationToken cancellationToken)
    {
        var summary = await summaries.GetAsync(id, cancellationToken);
        return summary is null ? NotFound() : Ok(summary);
    }

    /// <summary>Genererer et nyt AI-resumé af filmens nyeste anmeldelser og gemmer det (erstatter det forrige).</summary>
    [HttpPost("{id}/review-summary")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<MovieReviewSummaryDto>> GenerateReviewSummary(uint id, CancellationToken cancellationToken)
    {
        var result = await summaries.GenerateAsync(id, cancellationToken);
        return result.Status switch
        {
            ServiceStatus.Ok => Ok(result.Value),
            ServiceStatus.NotFound => NotFound(),
            ServiceStatus.Conflict => Problem(statusCode: StatusCodes.Status409Conflict, title: "Filmen har ingen anmeldelser at opsummere."),
            ServiceStatus.Unavailable => Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "AI-berigelsen er slået fra, eller Ollama svarer ikke."),
            _ => throw new InvalidOperationException($"Ukendt status: {result.Status}"),
        };
    }
}
