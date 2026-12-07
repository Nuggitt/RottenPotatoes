using System.ComponentModel.DataAnnotations;

namespace RottenPotatoes.Api.DTOs;

/// <summary>Film som den returneres fra API'et. Entities eksponeres aldrig direkte.</summary>
public class MovieDto
{
    public uint Id { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>Spilletid i minutter.</summary>
    public ushort? Duration { get; set; }

    public DateOnly? ReleaseDate { get; set; }

    public string? Resume { get; set; }

    public string? Language { get; set; }

    public string? AgeRating { get; set; }

    /// <summary>Gennemsnit af filmens ratings (0 hvis ingen ratings). Gemmes på filmen og kan ikke sættes af klienten.</summary>
    public decimal AverageRating { get; set; }

    public List<GenreDto> Genres { get; set; } = [];
}

/// <summary>Række fra GET /api/{database}/movies/top.</summary>
public class TopRatedMovieDto
{
    public uint MovieId { get; set; }

    public string Title { get; set; } = string.Empty;

    /// <summary>Gennemsnit af filmens ratings med to decimaler.</summary>
    public decimal AverageRating { get; set; }

    public long NumberOfRatings { get; set; }
}

/// <summary>
/// Body til POST /api/{database}/movies. Kun de felter, brugeren må sætte: Id, AverageRating,
/// CreatedAt og UpdatedAt sættes af systemet. Grænserne matcher kolonnerne i MySQL-tabellen Movies.
/// </summary>
public class CreateMovieDto
{
    [Required]
    [StringLength(255)]
    public string Title { get; set; } = string.Empty;

    /// <summary>Spilletid i minutter (skal være over 0).</summary>
    [Range(1, ushort.MaxValue)]
    public ushort? Duration { get; set; }

    public DateOnly? ReleaseDate { get; set; }

    public string? Resume { get; set; }

    [StringLength(50)]
    public string? Language { get; set; }

    [StringLength(20)]
    public string? AgeRating { get; set; }
}

/// <summary>Body til PUT /api/{database}/movies/{id}. Samme felter som ved oprettelse (PUT erstatter hele filmen).</summary>
public class UpdateMovieDto : CreateMovieDto
{
}
