namespace RottenPotatoes.Api.DTOs;

/// <summary>AI-genereret resumé af en films anmeldelser, som det er gemt i databasen.</summary>
public class MovieReviewSummaryDto
{
    public uint MovieId { get; set; }

    /// <summary>Publikums samlede vurdering.</summary>
    public string Summary { get; set; } = string.Empty;

    /// <summary>Det, anmelderne roser.</summary>
    public string Praise { get; set; } = string.Empty;

    /// <summary>Det, anmelderne kritiserer.</summary>
    public string Criticism { get; set; } = string.Empty;

    /// <summary>Antal anmeldelser, der blev sendt til modellen.</summary>
    public uint ReviewCount { get; set; }

    /// <summary>Den Ollama-model, der genererede resuméet.</summary>
    public string Model { get; set; } = string.Empty;

    public DateTime GeneratedAt { get; set; }
}
