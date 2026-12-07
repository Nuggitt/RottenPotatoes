using RottenPotatoes.Api.DTOs;

namespace RottenPotatoes.Api.Interfaces;

/// <summary>
/// CRUD, pagination, filtrering og sortering for Movies. Fælles kontrakt for alle databaser:
/// MySqlMovieService (EF Core) og MongoMovieService (MongoDB.Driver).
/// </summary>
public interface IMovieService
{
    Task<PagedResult<MovieDto>> GetMoviesAsync(MovieQuery query, CancellationToken cancellationToken = default);

    Task<MovieDto?> GetMovieByIdAsync(uint id, CancellationToken cancellationToken = default);

    /// <summary>
    /// De bedst ratede film, sorteret efter gennemsnit og derefter antal ratings.
    /// Film uden ratings er ikke med.
    /// </summary>
    Task<List<TopRatedMovieDto>> GetTopRatedMoviesAsync(int limit, CancellationToken cancellationToken = default);

    Task<MovieDto> CreateMovieAsync(CreateMovieDto dto, CancellationToken cancellationToken = default);

    Task<bool> UpdateMovieAsync(uint id, UpdateMovieDto dto, CancellationToken cancellationToken = default);

    Task<bool> DeleteMovieAsync(uint id, CancellationToken cancellationToken = default);
}
