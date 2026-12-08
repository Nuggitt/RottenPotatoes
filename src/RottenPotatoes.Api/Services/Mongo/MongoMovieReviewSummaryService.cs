using MongoDB.Driver;
using MongoDB.Driver.Linq;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Services.Ai;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// AI-resuméer af anmeldelser i MongoDB. Resuméet er indlejret i filmdokumentet (movies.reviewSummary),
/// fordi det hører til præcis én film og læses sammen med den. Det forsvinder derfor også, når
/// filmen slettes, uden ekstra kode.
/// </summary>
public sealed class MongoMovieReviewSummaryService(IMongoDatabase database, ReviewSummaryGenerator generator)
    : IMovieReviewSummaryService
{
    private readonly IMongoCollection<MovieDocument> _movies = database.GetCollection<MovieDocument>(MongoCollections.Movies);
    private readonly IMongoCollection<RatingDocument> _ratings = database.GetCollection<RatingDocument>(MongoCollections.Ratings);

    public async Task<MovieReviewSummaryDto?> GetAsync(uint movieId, CancellationToken cancellationToken = default)
    {
        var summary = await _movies.AsQueryable()
            .Where(m => m.Id == movieId)
            .Select(m => m.ReviewSummary)
            .FirstOrDefaultAsync(cancellationToken);

        return summary is null ? null : new MovieReviewSummaryDto
        {
            MovieId = movieId,
            Summary = summary.Summary,
            Praise = summary.Praise,
            Criticism = summary.Criticism,
            ReviewCount = (uint)summary.ReviewCount,
            Model = summary.Model,
            GeneratedAt = summary.GeneratedAt,
        };
    }

    public async Task<ServiceResult<MovieReviewSummaryDto>> GenerateAsync(uint movieId, CancellationToken cancellationToken = default)
    {
        if (!generator.Enabled)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        var movie = await _movies.AsQueryable()
            .Where(m => m.Id == movieId)
            .Select(m => new { m.Title, m.AverageRating })
            .FirstOrDefaultAsync(cancellationToken);
        if (movie is null)
        {
            return ServiceResult<MovieReviewSummaryDto>.NotFound();
        }

        // Begge opslag bruger indexet ratings { target.type, target.id }.
        var ratingCount = await _ratings.CountDocumentsAsync(
            r => r.Target.Type == RatingTarget.Movie && r.Target.Id == movieId, cancellationToken: cancellationToken);
        var reviews = (await _ratings.AsQueryable()
            .Where(r => r.Target.Type == RatingTarget.Movie && r.Target.Id == movieId && r.Review != null)
            .OrderByDescending(r => r.Review!.CreatedAt)
            .ThenByDescending(r => r.Review!.Id)
            .Take(ReviewSummaryGenerator.MaxReviews)
            .Select(r => new { r.Score, r.Review!.Content })
            .ToListAsync(cancellationToken))
            .Select(r => new ReviewForSummary(r.Score, r.Content))
            .ToList();
        if (reviews.Count == 0)
        {
            return ServiceResult<MovieReviewSummaryDto>.Conflict();
        }

        var summary = await generator.GenerateAsync(movieId, movie.Title, ratingCount, movie.AverageRating, reviews, cancellationToken);
        if (summary is null)
        {
            return new ServiceResult<MovieReviewSummaryDto>(ServiceStatus.Unavailable);
        }

        // Ét atomisk $set på filmdokumentet erstatter et eventuelt tidligere resumé.
        var embedded = new EmbeddedReviewSummary
        {
            Summary = summary.Summary,
            Praise = summary.Praise,
            Criticism = summary.Criticism,
            ReviewCount = (int)summary.ReviewCount,
            Model = summary.Model,
            GeneratedAt = summary.GeneratedAt,
        };
        var updated = await _movies.UpdateOneAsync(m => m.Id == movieId,
            Builders<MovieDocument>.Update.Set(m => m.ReviewSummary, embedded), cancellationToken: cancellationToken);

        // Filmen kan være slettet, mens modellen arbejdede.
        return updated.MatchedCount == 0 ? ServiceResult<MovieReviewSummaryDto>.NotFound() : ServiceResult<MovieReviewSummaryDto>.Ok(summary);
    }
}
