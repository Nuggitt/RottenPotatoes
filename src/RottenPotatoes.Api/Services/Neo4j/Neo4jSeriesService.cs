using Neo4j.Driver;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;

namespace RottenPotatoes.Api.Services.Neo4j;

public sealed class Neo4jSeriesService(Neo4jTitleStore titles) : ISeriesService
{
    public Task<PagedResult<SeriesDto>> GetSeriesAsync(SeriesQuery query, CancellationToken cancellationToken = default) =>
        titles.ListAsync(Neo4jTitleStore.Series, "seasons", query, query.Title, query.Language, query.GenreId, ToSeries, cancellationToken);

    public Task<SeriesDto?> GetSeriesByIdAsync(uint id, CancellationToken cancellationToken = default) =>
        titles.FindAsync(Neo4jTitleStore.Series, id, ToSeries, cancellationToken);

    public Task<SeriesDto> CreateSeriesAsync(CreateSeriesDto dto, CancellationToken cancellationToken = default) =>
        titles.CreateAsync(Neo4jTitleStore.Series, Fields(dto), ToSeries, cancellationToken);

    public Task<bool> UpdateSeriesAsync(uint id, UpdateSeriesDto dto, CancellationToken cancellationToken = default) =>
        titles.UpdateAsync(Neo4jTitleStore.Series, id, Fields(dto), cancellationToken);

    public Task<bool> DeleteSeriesAsync(uint id, CancellationToken cancellationToken = default) =>
        titles.DeleteAsync(Neo4jTitleStore.Series, id, cancellationToken);

    private static Dictionary<string, object?> Fields(CreateSeriesDto dto) => new()
    {
        ["title"] = dto.Title,
        ["releaseDate"] = dto.ReleaseDate is { } date ? new LocalDate(date) : null,
        ["resume"] = dto.Resume,
        ["language"] = dto.Language,
        ["ageRating"] = dto.AgeRating,
        ["seasons"] = (long?)dto.Seasons,
        ["episodeCount"] = (long?)dto.Episodes,
    };

    private static SeriesDto ToSeries(Neo4jTitleRow row) => new()
    {
        Id = row.Id,
        Title = row.Title,
        ReleaseDate = row.ReleaseDate,
        Resume = row.Resume,
        Language = row.Language,
        AgeRating = row.AgeRating,
        Seasons = row.Number("seasons"),
        Episodes = row.Number("episodeCount"),
        AverageRating = row.AverageRating,
        Genres = row.Genres,
    };
}
