using Microsoft.EntityFrameworkCore;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services.Ai;
using RottenPotatoes.Data.Context;

namespace RottenPotatoes.Api.Services.MySql;

/// <summary>AI-resuméer af anmeldelser, gemt i tabellen MovieReviewSummaries.</summary>
public sealed class MySqlMovieReviewSummaryService(RottenPotatoesDbContext context, ReviewSummaryGenerator generator)
    : IMovieReviewSummaryService
{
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
        if (!generator.Enabled)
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
            .Take(ReviewSummaryGenerator.MaxReviews)
            .Select(r => new ReviewForSummary(r.Rating.Score, r.Content))
            .ToListAsync(cancellationToken);
        if (reviews.Count == 0)
        {
            return ServiceResult<MovieReviewSummaryDto>.Conflict();
        }

        var summary = await generator.GenerateAsync(movieId, movie.Title, movie.RatingCount, movie.AverageRating, reviews, cancellationToken);
        if (summary is null)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        // Én atomisk upsert: to samtidige genereringer giver én række, og den sidste vinder.
        await context.Database.ExecuteSqlAsync($"""
            INSERT INTO MovieReviewSummaries (MovieId, Summary, Praise, Criticism, ReviewCount, Model, GeneratedAt)
            VALUES ({movieId}, {summary.Summary}, {summary.Praise}, {summary.Criticism}, {summary.ReviewCount}, {summary.Model}, {summary.GeneratedAt}) AS new
            ON DUPLICATE KEY UPDATE Summary = new.Summary, Praise = new.Praise, Criticism = new.Criticism,
                ReviewCount = new.ReviewCount, Model = new.Model, GeneratedAt = new.GeneratedAt
            """, cancellationToken);

        return ServiceResult<MovieReviewSummaryDto>.Ok(summary);
    }
}
