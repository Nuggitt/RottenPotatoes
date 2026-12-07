using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jMovieService(Neo4jTitleStore titles, Neo4jTransactions transactions) : IMovieService
{
    public Task<PagedResult<MovieDto>> GetMoviesAsync(MovieQuery query, CancellationToken cancellationToken = default) =>
        titles.ListAsync(Neo4jTitleStore.Movie, "duration", query, query.Title, query.Language, query.GenreId, ToMovie, cancellationToken);

    public Task<MovieDto?> GetMovieByIdAsync(uint id, CancellationToken cancellationToken = default) =>
        titles.FindAsync(Neo4jTitleStore.Movie, id, ToMovie, cancellationToken);

    public Task<List<TopRatedMovieDto>> GetTopRatedMoviesAsync(int limit, CancellationToken cancellationToken = default) =>
        transactions.ReadAsync(async tx =>
        {
            var cursor = await tx.RunAsync("""
                MATCH (movie:Movie)<-[:RATES]-(rating:Rating)
                WITH movie, round(avg(rating.score), 2, 'HALF_UP') AS averageRating, count(*) AS numberOfRatings
                RETURN movie.id AS id, movie.title AS title, averageRating, numberOfRatings
                ORDER BY averageRating DESC, numberOfRatings DESC, id LIMIT $limit
                """, new { limit });
            return await cursor.ToListAsync(record => new TopRatedMovieDto
            {
                MovieId = checked((uint)record["id"].As<long>()),
                Title = record["title"].As<string>(),
                AverageRating = (decimal)record["averageRating"].As<double>(),
                NumberOfRatings = record["numberOfRatings"].As<long>(),
            });
        }, cancellationToken);

    public Task<MovieDto> CreateMovieAsync(CreateMovieDto dto, CancellationToken cancellationToken = default) =>
        titles.CreateAsync(Neo4jTitleStore.Movie, Fields(dto), ToMovie, cancellationToken);

    public Task<bool> UpdateMovieAsync(uint id, UpdateMovieDto dto, CancellationToken cancellationToken = default) =>
        titles.UpdateAsync(Neo4jTitleStore.Movie, id, Fields(dto), cancellationToken);

    public Task<bool> DeleteMovieAsync(uint id, CancellationToken cancellationToken = default) =>
        titles.DeleteAsync(Neo4jTitleStore.Movie, id, cancellationToken);

    private static Dictionary<string, object?> Fields(CreateMovieDto dto) => new()
    {
        ["title"] = dto.Title,
        ["duration"] = (long?)dto.Duration,
        ["releaseDate"] = dto.ReleaseDate is { } date ? new LocalDate(date) : null,
        ["resume"] = dto.Resume,
        ["language"] = dto.Language,
        ["ageRating"] = dto.AgeRating,
    };

    private static MovieDto ToMovie(Neo4jTitleRow row) => new()
    {
        Id = row.Id,
        Title = row.Title,
        Duration = row.Number("duration"),
        ReleaseDate = row.ReleaseDate,
        Resume = row.Resume,
        Language = row.Language,
        AgeRating = row.AgeRating,
        AverageRating = row.AverageRating,
        Genres = row.Genres,
    };
}
