using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using RottenPotatoes.Api.DTOs;
using RottenPotatoes.Api.Interfaces;
using RottenPotatoes.Data.Context;
using RottenPotatoes.Data.Entities;

namespace RottenPotatoes.Api.Services.MySql;

/// <summary>
/// CRUD for film i MySQL. EF Core oversætter LINQ til SQL med parametre, og rå SQL skrives kun som
/// interpolerede strenge (parametre), aldrig med strengsammensætning -> ingen SQL injection.
/// </summary>
public class MySqlMovieService : IMovieService
{
    private readonly RottenPotatoesDbContext _context;

    public MySqlMovieService(RottenPotatoesDbContext context)
    {
        _context = context;
    }

    /// <summary>
    /// Movie -> MovieDto. Bruges i Select, så SQL kun henter de kolonner, DTO'en skal bruge.
    /// Genrerne hentes via MovieGenres; EF laver selv JOIN'et.
    /// </summary>
    private static readonly Expression<Func<Movie, MovieDto>> ToDto = m => new MovieDto
    {
        Id = m.Id,
        Title = m.Title,
        Duration = m.Duration,
        ReleaseDate = m.ReleaseDate,
        Resume = m.Resume,
        Language = m.Language,
        AgeRating = m.AgeRating,
        AverageRating = m.AverageRating,
        Genres = m.Genres
            .OrderBy(g => g.Name)
            .Select(g => new GenreDto { Id = g.Id, Name = g.Name })
            .ToList(),
    };

    /// <summary>
    /// Filtrerer, tæller (før pagination), sorterer og henter én side. Hvert filter bruges kun,
    /// hvis det er udfyldt. Der sorteres kun på faste felter, så brugerens tekst aldrig kommer ind
    /// i SQL, og ukendt SortBy sorterer efter id. ThenBy(Id) giver en stabil rækkefølge, når flere
    /// film har samme værdi.
    /// </summary>
    public async Task<PagedResult<MovieDto>> GetMoviesAsync(MovieQuery query, CancellationToken cancellationToken = default)
    {
        IQueryable<Movie> movies = _context.Movies.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Title))
        {
            movies = movies.Where(m => m.Title.Contains(query.Title));
        }

        if (query.GenreId is not null)
        {
            movies = movies.Where(m => m.Genres.Any(g => g.Id == query.GenreId));
        }

        if (!string.IsNullOrWhiteSpace(query.Language))
        {
            movies = movies.Where(m => m.Language == query.Language);
        }

        var totalCount = await movies.CountAsync(cancellationToken);

        IOrderedQueryable<Movie> Sort<TKey>(Expression<Func<Movie, TKey>> key) =>
            query.SortDescending ? movies.OrderByDescending(key) : movies.OrderBy(key);

        var sorted = query.SortBy?.ToLowerInvariant() switch
        {
            "title" => Sort(m => m.Title),
            "releasedate" => Sort(m => m.ReleaseDate),
            "duration" => Sort(m => m.Duration),
            "averagerating" => Sort(m => m.AverageRating),
            _ => Sort(m => m.Id),
        };

        var items = await sorted
            .ThenBy(m => m.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(ToDto)
            .ToListAsync(cancellationToken);

        return new PagedResult<MovieDto>
        {
            Items = items,
            Page = query.Page,
            PageSize = query.PageSize,
            TotalCount = totalCount,
        };
    }

    public async Task<MovieDto?> GetMovieByIdAsync(uint id, CancellationToken cancellationToken = default)
    {
        return await _context.Movies
            .AsNoTracking()
            .Where(m => m.Id == id)
            .Select(ToDto)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Kalder proceduren GetTopRatedMovies med limit som MySQL-parameter.
    /// Ingen LINQ-operatorer før ToListAsync, fordi CALL ikke kan stå i en subquery.
    /// </summary>
    public async Task<List<TopRatedMovieDto>> GetTopRatedMoviesAsync(int limit, CancellationToken cancellationToken = default)
    {
        return await _context.Database
            .SqlQuery<TopRatedMovieDto>($"CALL GetTopRatedMovies({limit})")
            .ToListAsync(cancellationToken);
    }

    /// <summary>
    /// INSERT'er filmen med de felter, brugeren må sætte, og henter den igen, så svaret har
    /// de værdier, MySQL selv sætter (Id, CreatedAt og UpdatedAt).
    /// </summary>
    public async Task<MovieDto> CreateMovieAsync(CreateMovieDto dto, CancellationToken cancellationToken = default)
    {
        var movie = new Movie
        {
            Title = dto.Title,
            Duration = dto.Duration,
            ReleaseDate = dto.ReleaseDate,
            Resume = dto.Resume,
            Language = dto.Language,
            AgeRating = dto.AgeRating,
        };

        _context.Movies.Add(movie);
        await _context.SaveChangesAsync(cancellationToken);

        return (await GetMovieByIdAsync(movie.Id, cancellationToken))!;
    }

    /// <summary>
    /// EF holder øje med ændringerne og laver et UPDATE med kun de felter, der er ændret.
    /// AverageRating røres ikke, så triggerens værdi bevares.
    /// </summary>
    public async Task<bool> UpdateMovieAsync(uint id, UpdateMovieDto dto, CancellationToken cancellationToken = default)
    {
        var movie = await _context.Movies.FindAsync([id], cancellationToken);

        if (movie is null)
        {
            return false;
        }

        movie.Title = dto.Title;
        movie.Duration = dto.Duration;
        movie.ReleaseDate = dto.ReleaseDate;
        movie.Resume = dto.Resume;
        movie.Language = dto.Language;
        movie.AgeRating = dto.AgeRating;

        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// Ét DELETE direkte i databasen. ON DELETE CASCADE fjerner også filmens
    /// ratings, reviews og koblinger til genrer, skuespillere osv.
    /// </summary>
    public async Task<bool> DeleteMovieAsync(uint id, CancellationToken cancellationToken = default)
    {
        var deletedRows = await _context.Movies
            .Where(m => m.Id == id)
            .ExecuteDeleteAsync(cancellationToken);

        return deletedRows > 0;
    }
}
