using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services.Ai;
using RottenPotatoes.Data.Context;

namespace RottenPotatoes.Api.Services.MySql;

/// <summary>AI-resuméer af anmeldelser, gemt i tabellen MovieReviewSummaries.</summary>
public sealed class MySqlMovieReviewSummaryService(
    RottenPotatoesDbContext context,
    OllamaClient ollama,
    TimeProvider timeProvider,
    ILogger<MySqlMovieReviewSummaryService> logger) : IMovieReviewSummaryService
{
    /// <summary>De nyeste anmeldelser. Begrænser prompten, så den passer i modellens kontekst.</summary>
    private const int MaxReviews = 25;

    public Task<MovieReviewSummaryDto?> GetAsync(uint movieId, CancellationToken cancellationToken = default)
        => context.MovieReviewSummaries
            .AsNoTracking()
            .Where(s => s.MovieId == movieId)
            .Select(s => new MovieReviewSummaryDto
            {
                MovieId = s.MovieId,
                Summary = s.Summary,
                Praise = s.Praise,
                Criticism = s.Criticism,
                ReviewCount = s.ReviewCount,
                Model = s.Model,
                // MySQL datetime har ingen tidszone; værdien gemmes altid i UTC.
                GeneratedAt = DateTime.SpecifyKind(s.GeneratedAt, DateTimeKind.Utc),
            })
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ServiceResult<MovieReviewSummaryDto>> GenerateAsync(uint movieId, CancellationToken cancellationToken = default)
    {
        if (!ollama.Enabled)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        var movie = await context.Movies
            .AsNoTracking()
            .Where(m => m.Id == movieId)
            .Select(m => new { m.Title, m.AverageRating, RatingCount = m.Ratings.Count })
            .FirstOrDefaultAsync(cancellationToken);
        if (movie is null)
        {
            return ServiceResult<MovieReviewSummaryDto>.NotFound();
        }

        var reviews = await context.Reviews
            .AsNoTracking()
            .Where(r => r.Rating.MovieId == movieId)
            .OrderByDescending(r => r.CreatedAt)
            .ThenByDescending(r => r.Id)
            .Take(MaxReviews)
            .Select(r => new ReviewForSummary(r.Rating.Score, r.Content))
            .ToListAsync(cancellationToken);
        if (reviews.Count == 0)
        {
            return ServiceResult<MovieReviewSummaryDto>.Conflict();
        }

        ReviewSummaryText text;
        try
        {
            text = await ollama.SummarizeReviewsAsync(movie.Title, movie.RatingCount, movie.AverageRating, reviews, cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested
            && ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException)
        {
            logger.LogWarning(ex, "AI-resumé af film {MovieId} fejlede.", movieId);
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        // Kolonnen er datetime uden brøkdele af sekunder.
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var generatedAt = now.AddTicks(-(now.Ticks % TimeSpan.TicksPerSecond));
        var reviewCount = (uint)reviews.Count;
        var model = ollama.Model;

        // Én atomisk upsert: to samtidige genereringer giver én række, og den sidste vinder.
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO MovieReviewSummaries (MovieId, Summary, Praise, Criticism, ReviewCount, Model, GeneratedAt)
            VALUES ({movieId}, {text.Summary}, {text.Praise}, {text.Criticism}, {reviewCount}, {model}, {generatedAt}) AS new
            ON DUPLICATE KEY UPDATE Summary = new.Summary, Praise = new.Praise, Criticism = new.Criticism,
                ReviewCount = new.ReviewCount, Model = new.Model, GeneratedAt = new.GeneratedAt
            """, cancellationToken);

        return ServiceResult<MovieReviewSummaryDto>.Ok(new MovieReviewSummaryDto
        {
            MovieId = movieId,
            Summary = text.Summary,
            Praise = text.Praise,
            Criticism = text.Criticism,
            ReviewCount = reviewCount,
            Model = model,
            GeneratedAt = generatedAt,
        });
    }
}
