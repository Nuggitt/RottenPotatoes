using System.Text.Json;
using RottenPotatoes.Api.DTOs;

namespace RottenPotatoes.Api.Services.Ai;

/// <summary>
/// Fælles del af AI-berigelsen for alle tre databaser: kalder Ollama og bygger det resumé, som
/// hver database-service derefter gemmer. Databaserne henter selv filmens anmeldelser.
/// </summary>
public sealed class ReviewSummaryGenerator(OllamaClient ollama, TimeProvider timeProvider, ILogger<ReviewSummaryGenerator> logger)
{
    /// <summary>De nyeste anmeldelser. Begrænser prompten, så den passer i modellens kontekst.</summary>
    public const int MaxReviews = 25;

    public bool Enabled => ollama.Enabled;

    /// <summary>Det nye resumé, eller null hvis Ollama ikke svarer eller svarer ugyldigt (logges).</summary>
    public async Task<MovieReviewSummaryDto?> GenerateAsync(uint movieId, string title, long ratingCount, decimal averageRating,
        IReadOnlyList<ReviewForSummary> reviews, CancellationToken cancellationToken)
    {
        ReviewSummaryText text;
        try
        {
            text = await ollama.SummarizeReviewsAsync(title, ratingCount, averageRating, reviews, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            logger.LogWarning(ex, "AI-resumé af film {MovieId} fejlede.", movieId);
            return null;
        }

        // Hele sekunder i UTC, så alle tre databaser gemmer og returnerer samme tidspunkt.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        return new MovieReviewSummaryDto
        {
            MovieId = movieId,
            Summary = text.Summary,
            Praise = text.Praise,
            Criticism = text.Criticism,
            ReviewCount = (uint)reviews.Count,
            Model = ollama.Model,
            GeneratedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond)),
        };
    }
}
