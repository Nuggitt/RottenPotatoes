using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Api.Security;

namespace RottenPotatoes.Api.Controllers;

/// <summary>
/// Endpoints for serier, skrevet én gang for alle databaser (samme opbygning som
/// MoviesControllerBase). Hver database har en lille controller, der arver herfra.
/// </summary>
[ApiController]
public abstract class SeriesControllerBase : ControllerBase
{
    private readonly ISeriesService _seriesService;

    protected SeriesControllerBase(ISeriesService seriesService)
    {
        _seriesService = seriesService;
    }

    // GET er åbent for alle ([AllowAnonymous] tilsidesætter databasens policy). POST, PUT og DELETE
    // kræver rollen Admin og et token fra samme database (401 uden token, 403 med forkert rolle/database).

    /// <summary>Henter serier med pagination, filtrering og sortering.</summary>
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<SeriesDto>>> GetSeries([FromQuery] SeriesQuery query, CancellationToken cancellationToken)
    {
        var result = await _seriesService.GetSeriesAsync(query, cancellationToken);

        return Ok(result);
    }

    /// <summary>Henter én serie ud fra id.</summary>
    [HttpGet("{id}")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SeriesDto>> GetSeriesById(uint id, CancellationToken cancellationToken)
    {
        var series = await _seriesService.GetSeriesByIdAsync(id, cancellationToken);

        if (series is null)
        {
            return NotFound();
        }

        return Ok(series);
    }

    /// <summary>Opretter en serie. Svarer 201 Created med en Location-header, der peger på GET .../series/{id}.</summary>
    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<SeriesDto>> CreateSeries(CreateSeriesDto dto, CancellationToken cancellationToken)
    {
        var series = await _seriesService.CreateSeriesAsync(dto, cancellationToken);

        return CreatedAtAction(nameof(GetSeriesById), new { id = series.Id }, series);
    }

    /// <summary>Opdaterer en serie (erstatter alle redigerbare felter).</summary>
    [HttpPut("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateSeries(uint id, UpdateSeriesDto dto, CancellationToken cancellationToken)
    {
        var updated = await _seriesService.UpdateSeriesAsync(id, dto, cancellationToken);

        if (!updated)
        {
            return NotFound();
        }

        return NoContent();
    }

    /// <summary>Sletter en serie. Seriens ratings og reviews slettes også.</summary>
    [HttpDelete("{id}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteSeries(uint id, CancellationToken cancellationToken)
    {
        var deleted = await _seriesService.DeleteSeriesAsync(id, cancellationToken);

        if (!deleted)
        {
            return NotFound();
        }

        return NoContent();
    }
}
