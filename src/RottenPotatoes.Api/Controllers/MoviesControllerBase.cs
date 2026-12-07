using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;

namespace RottenPotatoes.Api.Controllers;

/// <summary>
/// Endpoints for film, skrevet én gang for alle databaser. Hver database har en lille
/// controller, der arver herfra og kun bestemmer route og hvilken IMovieService der bruges,
/// fx MySqlMoviesController (api/mysql/movies) og MongoMoviesController (api/mongodb/movies).
/// </summary>
[ApiController]
public abstract class MoviesControllerBase : ControllerBase
{
    private readonly IMovieService _movieService;

    protected MoviesControllerBase(IMovieService movieService)
    {
        _movieService = movieService;
    }

    // GET er åbent for alle ([AllowAnonymous] tilsidesætter databasens policy). POST, PUT og DELETE
    // kræver rollen Admin og et token fra samme database (401 uden token, 403 med forkert rolle/database).

    /// <summary>Henter film med pagination, filtrering og sortering.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<MovieDto>>> GetMovies([FromQuery] MovieQuery query, CancellationToken cancellationToken)
    {
        var result = await _movieService.GetMoviesAsync(query, cancellationToken);

        return Ok(result);
    }

    /// <summary>Henter de bedst ratede film. Film uden ratings er ikke med.</summary>
    [HttpGet("top")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<List<TopRatedMovieDto>>> GetTopRatedMovies([FromQuery, Range(1, 100)] int limit = 10, CancellationToken cancellationToken = default)
    {
        var movies = await _movieService.GetTopRatedMoviesAsync(limit, cancellationToken);

        return Ok(movies);
    }

    /// <summary>Henter én film ud fra id.</summary>
    [HttpGet("{id}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MovieDto>> GetMovie(uint id, CancellationToken cancellationToken)
    {
        var movie = await _movieService.GetMovieByIdAsync(id, cancellationToken);

        if (movie is null)
        {
            return NotFound();
        }

        return Ok(movie);
    }

    /// <summary>Opretter en film. Svarer 201 Created med en Location-header, der peger på GET .../movies/{id}.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MovieDto>> CreateMovie(CreateMovieDto dto, CancellationToken cancellationToken)
    {
        var movie = await _movieService.CreateMovieAsync(dto, cancellationToken);

        return CreatedAtAction(nameof(GetMovie), new { id = movie.Id }, movie);
    }

    /// <summary>Opdaterer en film (erstatter alle redigerbare felter).</summary>
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateMovie(uint id, UpdateMovieDto dto, CancellationToken cancellationToken)
    {
        var updated = await _movieService.UpdateMovieAsync(id, dto, cancellationToken);

        if (!updated)
        {
            return NotFound();
        }

        return NoContent();
    }

    /// <summary>Sletter en film. Filmens ratings og reviews slettes også.</summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteMovie(uint id, CancellationToken cancellationToken)
    {
        var deleted = await _movieService.DeleteMovieAsync(id, cancellationToken);

        if (!deleted)
        {
            return NotFound();
        }

        return NoContent();
    }
}
