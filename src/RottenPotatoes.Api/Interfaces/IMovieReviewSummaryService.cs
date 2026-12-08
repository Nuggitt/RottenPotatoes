using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Services;

namespace RottenPotatoes.Api.Interfaces;

/// <summary>AI-berigelse: resuméer af en films anmeldelser, genereret af Ollama og gemt i databasen.</summary>
public interface IMovieReviewSummaryService
{
    /// <summary>Det gemte resumé, eller null hvis filmen ikke har et. Kalder aldrig AI.</summary>
    Task<MovieReviewSummaryDto?> GetAsync(uint movieId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Samler filmens anmeldelser, genererer et nyt resumé og gemmer det (erstatter det forrige).
    /// NotFound: filmen findes ikke. Conflict: filmen har ingen anmeldelser.
    /// Unavailable: AI er slået fra, eller Ollama svarer ikke.
    /// </summary>
    Task<ServiceResult<MovieReviewSummaryDto>> GenerateAsync(uint movieId, CancellationToken cancellationToken = default);
}
