using System.Linq.Expressions;
using MongoDB.Driver;
using MongoDB.Driver.Linq;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Data.Mongo;

namespace RottenPotatoes.Api.Services.Mongo;

/// <summary>
/// CRUD for film i MongoDB (collection "movies"). Samme opbygning som MySqlMovieService.
/// MongoDB.Driver oversætter LINQ til MongoDB-queries, hvor brugerens input altid sendes som
/// værdier og aldrig som en del af selve kommandoen -> ingen NoSQL injection.
/// Genrerne ligger indlejret i filmdokumentet, så der er ingen joins.
/// </summary>
public class MongoMovieService : IMovieService
{
    private readonly IMongoCollection<MovieDocument> _movies;
    private readonly IMongoCollection<RatingDocument> _ratings;
    private readonly MongoIdGenerator _idGenerator;

    public MongoMovieService(IMongoDatabase database, MongoIdGenerator idGenerator)
    {
        _movies = database.GetCollection<MovieDocument>(MongoCollections.Movies);
        _ratings = database.GetCollection<RatingDocument>(MongoCollections.Ratings);
        _idGenerator = idGenerator;
    }

    /// <summary>
    /// De felter, MovieDto skal bruge. Skuespillere, instruktører, priser og streamingtjenester
    /// ligger også i filmdokumentet, men hentes ikke ($project), så MongoDB sender mindre data.
    /// </summary>
    private static readonly Expression<Func<MovieDocument, MovieDocument>> DtoFields = m => new MovieDocument
    {
        Id = m.Id,
        Title = m.Title,
        Duration = m.Duration,
        ReleaseDate = m.ReleaseDate,
        Resume = m.Resume,
        Language = m.Language,
        AgeRating = m.AgeRating,
        AverageRating = m.AverageRating,
        Genres = m.Genres,
    };

    /// <summary>
    /// MovieDocument -> MovieDto. Køres i C# efter hentningen, fordi dokumentet gemmer id som int
    /// og datoer som DateTime, mens DTO'en bruger uint og DateOnly (som MySQL).
    /// </summary>
    private static MovieDto ToDto(MovieDocument m) => new()
    {
        Id = (uint)m.Id,
        Title = m.Title,
        Duration = (ushort?)m.Duration,
        ReleaseDate = MongoDates.ToDateOnly(m.ReleaseDate),
        Resume = m.Resume,
        Language = m.Language,
        AgeRating = m.AgeRating,
        AverageRating = m.AverageRating,
        Genres = m.Genres
            .OrderBy(g => g.Name)
            .Select(g => new GenreDto { Id = (ushort)g.Id, Name = g.Name })
            .ToList(),
    };

    /// <summary>
    /// Filtrerer, tæller (før pagination), sorterer og henter én side. Hvert filter bruges kun,
    /// hvis det er udfyldt. Der sorteres kun på faste felter, og ukendt SortBy sorterer efter id.
    /// ThenBy(Id) giver en stabil rækkefølge, når flere film har samme værdi; ved sortering efter
    /// id er den unødvendig, og MongoDB tillader ikke samme felt to gange i $sort. Kollationen gør
    /// sammenligning og sortering af tekst som i MySQL (se <see cref="MongoCollations"/>).
    /// </summary>
    public async Task<PagedResult<MovieDto>> GetMoviesAsync(MovieQuery query, CancellationToken cancellationToken = default)
    {
        IQueryable<MovieDocument> movies = _movies.AsQueryable(new AggregateOptions { Collation = MongoCollations.CaseAndAccentInsensitive });

        if (!string.IsNullOrWhiteSpace(query.Title))
        {
            // Bliver til et $regex med "i" (ingen forskel på store/små bogstaver). Driveren escaper
            // teksten, så tegn som . og * søges bogstaveligt.
            movies = movies.Where(m => m.Title.ToLower().Contains(query.Title.ToLower()));
        }

        if (query.GenreId is not null)
        {
            // Søger i det indlejrede genres-array ($elemMatch).
            movies = movies.Where(m => m.Genres.Any(g => g.Id == query.GenreId));
        }

        if (!string.IsNullOrWhiteSpace(query.Language))
        {
            movies = movies.Where(m => m.Language == query.Language);
        }

        var totalCount = await movies.CountAsync(cancellationToken);

        IOrderedQueryable<MovieDocument> Sort<TKey>(Expression<Func<MovieDocument, TKey>> key) =>
            (query.SortDescending ? movies.OrderByDescending(key) : movies.OrderBy(key)).ThenBy(m => m.Id);

        var sorted = query.SortBy?.ToLowerInvariant() switch
        {
            "title" => Sort(m => m.Title),
            "releasedate" => Sort(m => m.ReleaseDate),
            "duration" => Sort(m => m.Duration),
            "averagerating" => Sort(m => m.AverageRating),
            _ => query.SortDescending ? movies.OrderByDescending(m => m.Id) : movies.OrderBy(m => m.Id),
        };

        var documents = await sorted
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(DtoFields)
            .ToListAsync(cancellationToken);

        return new PagedResult<MovieDto>
        {
            Items = documents.Select(ToDto).ToList(),
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = totalCount,
        };
    }

    public async Task<MovieDto?> GetMovieByIdAsync(uint id, CancellationToken cancellationToken = default)
    {
        var document = await _movies.AsQueryable()
            .Where(m => m.Id == id)
            .Select(DtoFields)
            .FirstOrDefaultAsync(cancellationToken);

        return document is null ? null : ToDto(document);
    }

    /// <summary>
    /// Svarer til viewet MovieRatingOverview og proceduren GetTopRatedMovies i MySQL: en
    /// aggregation pipeline over ratings ($match, $group med $avg og $count, $sort, $limit).
    /// Gennemsnittet afrundes til to decimaler før sorteringen, som i MySQL (DECIMAL(4,2)).
    /// Titlerne hentes bagefter i én query, da ratings kun har filmens id.
    /// </summary>
    public async Task<List<TopRatedMovieDto>> GetTopRatedMoviesAsync(int limit, CancellationToken cancellationToken = default)
    {
        var topRated = await _ratings.AsQueryable()
            .Where(r => r.Target.Type == RatingTarget.Movie)
            .GroupBy(r => r.Target.Id)
            .Select(g => new
            {
                MovieId = g.Key,
                AverageRating = Math.Round(g.Average(r => r.Score), 2),
                NumberOfRatings = g.LongCount(),
            })
            .OrderByDescending(x => x.AverageRating)
            .ThenByDescending(x => x.NumberOfRatings)
            .Take(limit)
            .ToListAsync(cancellationToken);

        var movieIds = topRated.Select(x => x.MovieId).ToList();

        var titles = await _movies.AsQueryable()
            .Where(m => movieIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Title })
            .ToListAsync(cancellationToken);

        var titleById = titles.ToDictionary(m => m.Id, m => m.Title);

        return topRated
            .Select(x => new TopRatedMovieDto
            {
                MovieId = (uint)x.MovieId,
                Title = titleById[x.MovieId],
                AverageRating = x.AverageRating,
                NumberOfRatings = x.NumberOfRatings,
            })
            .ToList();
    }

    /// <summary>
    /// Indsætter et nyt filmdokument. MySQL sætter selv Id, CreatedAt og UpdatedAt; her gør
    /// servicen det: id'et kommer fra <see cref="MongoIdGenerator"/>. Den nye film har ingen
    /// ratings, genrer eller skuespillere endnu.
    /// </summary>
    public async Task<MovieDto> CreateMovieAsync(CreateMovieDto dto, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;

        var movie = new MovieDocument
        {
            Id = await _idGenerator.NextIdAsync(MongoCollections.Movies, cancellationToken),
            Title = dto.Title,
            Duration = dto.Duration,
            ReleaseDate = MongoDates.ToDateTime(dto.ReleaseDate),
            Resume = dto.Resume,
            Language = dto.Language,
            AgeRating = dto.AgeRating,
            AverageRating = 0.00m, // to decimaler, som i MySQL (DECIMAL(4,2))
            CreatedAt = now,
            UpdatedAt = now,
        };

        await _movies.InsertOneAsync(movie, cancellationToken: cancellationToken);

        return ToDto(movie);
    }

    /// <summary>
    /// Ét UpdateOne med $set på de redigerbare felter. averageRating og de indlejrede genrer,
    /// skuespillere osv. røres ikke. MySQL opdaterer UpdatedAt selv (ON UPDATE CURRENT_TIMESTAMP);
    /// i MongoDB sætter vi den her.
    /// </summary>
    public async Task<bool> UpdateMovieAsync(uint id, UpdateMovieDto dto, CancellationToken cancellationToken = default)
    {
        var update = Builders<MovieDocument>.Update
            .Set(m => m.Title, dto.Title)
            .Set(m => m.Duration, dto.Duration)
            .Set(m => m.ReleaseDate, MongoDates.ToDateTime(dto.ReleaseDate))
            .Set(m => m.Resume, dto.Resume)
            .Set(m => m.Language, dto.Language)
            .Set(m => m.AgeRating, dto.AgeRating)
            .Set(m => m.UpdatedAt, DateTime.UtcNow);

        var result = await _movies.UpdateOneAsync(m => m.Id == id, update, cancellationToken: cancellationToken);

        return result.MatchedCount > 0;
    }

    /// <summary>
    /// MongoDB har ingen ON DELETE CASCADE. Filmen og dens ratings (med deres indlejrede reviews)
    /// slettes derfor i én transaktion: enten forsvinder begge dele, eller ingen af dem, så der
    /// aldrig ligger ratings tilbage til en film, der ikke findes. Transaktioner kræver et
    /// replica set (compose.yaml). WithTransactionAsync committer og prøver igen ved midlertidige fejl.
    /// </summary>
    public async Task<bool> DeleteMovieAsync(uint id, CancellationToken cancellationToken = default)
    {
        using var session = await _movies.Database.Client.StartSessionAsync(cancellationToken: cancellationToken);

        return await session.WithTransactionAsync(async (transaction, ct) =>
        {
            var deleted = await _movies.DeleteOneAsync(transaction, m => m.Id == id, cancellationToken: ct);

            if (deleted.DeletedCount == 0)
            {
                return false;
            }

            await _ratings.DeleteManyAsync(transaction, r => r.Target.Type == RatingTarget.Movie && r.Target.Id == id, cancellationToken: ct);
            return true;
        }, cancellationToken: cancellationToken);
    }
}
