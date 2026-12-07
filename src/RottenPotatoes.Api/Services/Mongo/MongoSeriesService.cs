using System.Linq.Expressions;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// Samme opbygning som MongoMovieService. Forskelle: Seasons/EpisodeCount i stedet for Duration.
/// I modsætning til MySQL ligger averageRating gemt i seriedokumentet (beregnet af migratoren),
/// så den kan sorteres på uden at regne gennemsnittet ud for hver serie.
/// </summary>
public class MongoSeriesService : ISeriesService
{
    private readonly IMongoCollection<SeriesDocument> _series;
    private readonly IMongoCollection<RatingDocument> _ratings;
    private readonly MongoIdGenerator _idGenerator;

    public MongoSeriesService(IMongoDatabase database, MongoIdGenerator idGenerator)
    {
        _series = database.GetCollection<SeriesDocument>(MongoCollections.Series);
        _ratings = database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// De felter, SeriesDto skal bruge. Skuespillere, instruktører, priser og streamingtjenester
    /// ligger også i seriedokumentet, men hentes ikke ($project).
    /// </summary>
    private static readonly Expression<Func<SeriesDocument, SeriesDocument>> DtoFields = s => new SeriesDocument
    {
        Id = s.Id,
        Title = s.Title,
        ReleaseDate = s.ReleaseDate,
        Resume = s.Resume,
        Language = s.Language,
        AgeRating = s.AgeRating,
        Seasons = s.Seasons,
        EpisodeCount = s.EpisodeCount,
        AverageRating = s.AverageRating,
        Genres = s.Genres,
    };

    /// <summary>
    /// SeriesDocument -> SeriesDto. Køres i C# efter hentningen, fordi dokumentet gemmer id som int
    /// og datoer som DateTime, mens DTO'en bruger uint og DateOnly (som MySQL).
    /// </summary>
    private static SeriesDto ToDto(SeriesDocument s) => new()
    {
        Id = (uint)s.Id,
        Title = s.Title,
        ReleaseDate = MongoDates.ToDateOnly(s.ReleaseDate),
        Resume = s.Resume,
        Language = s.Language,
        AgeRating = s.AgeRating,
        Seasons = (ushort?)s.Seasons,
        Episodes = (ushort?)s.EpisodeCount,
        AverageRating = s.AverageRating,
        Genres = s.Genres
            .OrderBy(g => g.Name)
            .Select(g => new GenreDto { Id = (ushort)g.Id, Name = g.Name })
            .ToList(),
    };

    /// <summary>
    /// Filtrerer, tæller (før pagination), sorterer og henter én side. Hvert filter bruges kun,
    /// hvis det er udfyldt. Der sorteres kun på faste felter, og ukendt SortBy sorterer efter id.
    /// ThenBy(Id) giver en stabil rækkefølge, når flere serier har samme værdi; ved sortering efter
    /// id er den unødvendig, og MongoDB tillader ikke samme felt to gange i $sort. Kollationen gør
    /// sammenligning og sortering af tekst som i MySQL (se <see cref="MongoCollations"/>).
    /// </summary>
    public async Task<PagedResult<SeriesDto>> GetSeriesAsync(SeriesQuery query, CancellationToken cancellationToken = default)
    {
        IQueryable<SeriesDocument> series = _series.AsQueryable(new AggregateOptions { Collation = MongoCollations.CaseAndAccentInsensitive });

        if (!string.IsNullOrWhiteSpace(query.Title))
        {
            // Bliver til et $regex med "i" (ingen forskel på store/små bogstaver). Driveren escaper
            // teksten, så tegn som . og * søges bogstaveligt.
            series = series.Where(s => s.Title.ToLower().Contains(query.Title.ToLower()));
        }

        if (query.GenreId is not null)
        {
            // Søger i det indlejrede genres-array ($elemMatch).
            series = series.Where(s => s.Genres.Any(g => g.Id == query.GenreId));
        }

        if (!string.IsNullOrWhiteSpace(query.Language))
        {
            series = series.Where(s => s.Language == query.Language);
        }

        var totalCount = await series.CountAsync(cancellationToken);

        IOrderedQueryable<SeriesDocument> Sort<TKey>(Expression<Func<SeriesDocument, TKey>> key) =>
            (query.SortDescending ? series.OrderByDescending(key) : series.OrderBy(key)).ThenBy(s => s.Id);

        var sorted = query.SortBy?.ToLowerInvariant() switch
        {
            "title" => Sort(s => s.Title),
            "releasedate" => Sort(s => s.ReleaseDate),
            "seasons" => Sort(s => s.Seasons),
            "averagerating" => Sort(s => s.AverageRating),
            _ => query.SortDescending ? series.OrderByDescending(s => s.Id) : series.OrderBy(s => s.Id),
        };

        var documents = await sorted
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(DtoFields)
            .ToListAsync(cancellationToken);

        return new PagedResult<SeriesDto>
        {
            Items = documents.Select(ToDto).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = totalCount,
        };
    }

    public async Task<SeriesDto?> GetSeriesByIdAsync(uint id, CancellationToken cancellationToken = default)
    {
        var document = await _series.AsQueryable()
            .Where(s => s.Id == id)
            .Select(DtoFields)
            .FirstOrDefaultAsync(cancellationToken);

        return document is null ? null : ToDto(document);
    }

    /// <summary>
    /// Indsætter et nyt seriedokument. MySQL sætter selv Id, CreatedAt og UpdatedAt; her gør
    /// servicen det: id'et kommer fra <see cref="MongoIdGenerator"/>.
    /// </summary>
    public async Task<SeriesDto> CreateSeriesAsync(CreateSeriesDto dto, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var series = new SeriesDocument
        {
            Id = await _idGenerator.NextIdAsync(MongoCollections.Series, cancellationToken),
            Title = dto.Title,
            ReleaseDate = MongoDates.ToDateTime(dto.ReleaseDate),
            Resume = dto.Resume,
            Language = dto.Language,
            AgeRating = dto.AgeRating,
            Seasons = dto.Seasons,
            EpisodeCount = dto.Episodes,
            AverageRating = 0.00m, // to decimaler, som i MySQL (DECIMAL(4,2))
            CreatedAt = now,
            UpdatedAt = now,
        };

        await _series.InsertOneAsync(series, cancellationToken: cancellationToken);

        return ToDto(series);
    }

    /// <summary>
    /// Ét UpdateOne med $set på de redigerbare felter. averageRating og de indlejrede genrer,
    /// skuespillere osv. røres ikke. UpdatedAt sættes her (i MySQL gør databasen det selv).
    /// </summary>
    public async Task<bool> UpdateSeriesAsync(uint id, UpdateSeriesDto dto, CancellationToken cancellationToken = default)
    {
        var update = Builders<SeriesDocument>.Update
            .Set(s => s.Title, dto.Title)
            .Set(s => s.ReleaseDate, MongoDates.ToDateTime(dto.ReleaseDate))
            .Set(s => s.Resume, dto.Resume)
            .Set(s => s.Language, dto.Language)
            .Set(s => s.AgeRating, dto.AgeRating)
            .Set(s => s.Seasons, dto.Seasons)
            .Set(s => s.EpisodeCount, dto.Episodes)
            .Set(s => s.UpdatedAt, DateTime.UtcNow);

        var result = await _series.UpdateOneAsync(s => s.Id == id, update, cancellationToken: cancellationToken);

        return result.MatchedCount > 0;
    }

    /// <summary>
    /// Serien og dens ratings slettes i én transaktion, fordi MongoDB ikke har ON DELETE CASCADE
    /// (se MongoMovieService.DeleteMovieAsync).
    /// </summary>
    public async Task<bool> DeleteSeriesAsync(uint id, CancellationToken cancellationToken = default)
    {
        using var session = await _series.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        return await session.WithTransactionAsync(async (transaction, ct) =>
        {
            var deleted = await _series.DeleteOneAsync(transaction, s => s.Id == id, cancellationToken: ct);

            if (deleted.DeletedCount == 0)
            {
                return false;
            }

            await _ratings.DeleteManyAsync(transaction, r => r.Target.Type == RatingTarget.Series && r.Target.Id == id, cancellationToken: ct);
            return true;
        }, cancellationToken: cancellationToken);
    }
}
