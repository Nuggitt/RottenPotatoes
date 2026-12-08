using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace RottenPotatoes.Api.Services.Ai;

public sealed record ReviewForSummary(decimal Score, string Content);

public sealed record ReviewSummaryText(string Summary, string Praise, string Criticism);

/// <summary>
/// Kalder Ollamas /api/chat og beder om et struktureret JSON-svar (summary, praise, criticism).
/// Modellen får kun titlen, ratingstatistik og anmeldelsernes tekst og score, aldrig brugeroplysninger.
/// </summary>
public sealed class OllamaClient(HttpClient http, IOptions<OllamaSettings> options)
{
    private const int MaxReviewLength = 400;

    private const string SystemPrompt = """
        You summarize audience reviews of a movie for a review website.
        Use only the reviews you are given. Do not invent facts about the movie and do not mention individual reviewers.
        Write in English. Each field is at most three sentences.
        summary: the overall audience opinion. praise: what reviewers liked. criticism: what reviewers disliked.
        If reviewers mention nothing negative or positive, say so in that field.
        """;

    private static readonly object ResponseFormat = new
    {
        type = "object",
        properties = new
        {
            summary = new { type = "string" },
            praise = new { type = "string" },
            criticism = new { type = "string" },
        },
        required = new[] { "summary", "praise", "criticism" },
    };

    private static readonly JsonSerializerOptions ResponseJson = new() { PropertyNameCaseInsensitive = true };

    private readonly OllamaSettings _settings = options.Value;

    public bool Enabled => _settings.Enabled && http.BaseAddress is not null && !string.IsNullOrWhiteSpace(_settings.Model);

    public string Model => _settings.Model;

    public async Task<ReviewSummaryText> SummarizeReviewsAsync(string title, long ratingCount, decimal averageRating,
        IReadOnlyList<ReviewForSummary> reviews, CancellationToken cancellationToken)
    {
        var prompt = new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $"Movie: {title}\n")
            .Append(CultureInfo.InvariantCulture, $"Ratings: {ratingCount}, average score {averageRating:0.00} out of 10\n")
            .Append(CultureInfo.InvariantCulture, $"Reviews ({reviews.Count}):\n");
        foreach (var review in reviews)
        {
            var content = review.Content.Trim();
            if (content.Length > MaxReviewLength)
            {
                content = content[..MaxReviewLength] + "...";
            }
            prompt.Append(CultureInfo.InvariantCulture, $"- Score {review.Score:0.0}: {content.ReplaceLineEndings(" ")}\n");
        }

        var request = new
        {
            model = _settings.Model,
            stream = false,
            think = false,
            format = ResponseFormat,
            options = new { temperature = 0.2, num_ctx = 8192 },
            messages = new[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = prompt.ToString() },
            },
        };

        using var response = await http.PostAsJsonAsync("api/chat", request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var chat = await response.Content.ReadFromJsonAsync<ChatResponse>(cancellationToken);
        var result = JsonSerializer.Deserialize<ReviewSummaryText>(chat?.Message?.Content ?? "", ResponseJson);

        if (string.IsNullOrWhiteSpace(result?.Summary) || string.IsNullOrWhiteSpace(result.Praise) || string.IsNullOrWhiteSpace(result.Criticism))
        {
            throw new InvalidDataException("Ollama returnerede ikke et komplet resumé.");
        }

        return new ReviewSummaryText(result.Summary.Trim(), result.Praise.Trim(), result.Criticism.Trim());
    }

    private sealed record ChatResponse(ChatMessage? Message);

    private sealed record ChatMessage(string? Content);
}
