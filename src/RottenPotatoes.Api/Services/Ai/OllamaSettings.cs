namespace RottenPotatoes.Api.Services.Ai;

/// <summary>
/// Konfiguration af AI-berigelsen (sektionen "Ollama"). Sættes via OLLAMA_BASE_URL, OLLAMA_MODEL
/// og OLLAMA_ENABLED i .env. Er Enabled false, kalder API'et aldrig modellen, men gemte resuméer
/// kan stadig læses.
/// </summary>
public class OllamaSettings
{
    /// <summary>Ollamas adresse, fx http://100.x.y.z:11434 via Tailscale.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public bool Enabled { get; set; }
}
