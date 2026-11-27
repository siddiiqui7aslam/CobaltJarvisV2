using System.Net.Http.Headers;
using System.Security;
using System.Text;
using System.Text.Json;

namespace CobaltJarvis.Orchestrator.Speech;

public sealed record TtsAudioResult(byte[] AudioBytes, string ContentType);

public interface ITextToSpeechService
{
    Task<TtsAudioResult?> SynthesizeAsync(string text, CancellationToken ct = default);
}

public sealed class ConfigurableNeuralTtsService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<ConfigurableNeuralTtsService> logger) : ITextToSpeechService
{
    public async Task<TtsAudioResult?> SynthesizeAsync(string text, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var provider = configuration["Speech:TtsProvider"] ?? "BrowserFallback";

        return provider.ToLowerInvariant() switch
        {
            "openaicompatible" => await SynthesizeOpenAiCompatibleAsync(text, ct),
            "azure" => await SynthesizeAzureNeuralAsync(text, ct),
            _ => null
        };
    }

    private async Task<TtsAudioResult?> SynthesizeOpenAiCompatibleAsync(string text, CancellationToken ct)
    {
        var baseUrl = configuration["Speech:TtsBaseUrl"] ?? "http://localhost:8880/v1/audio/speech";
        var model = configuration["Speech:TtsModel"] ?? "kokoro";
        var voice = configuration["Speech:TtsVoice"] ?? "bm_george";
        var apiKey = configuration["Speech:TtsApiKey"];

        using var req = new HttpRequestMessage(HttpMethod.Post, baseUrl);
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
        }

        var payload = JsonSerializer.Serialize(new
        {
            model,
            input = text,
            voice,
            response_format = "mp3"
        });
        req.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        using var res = await httpClient.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            logger.LogWarning("OpenAI-compatible TTS failed with HTTP {Status}. Falling back to browser voice.", (int)res.StatusCode);
            return null;
        }

        var bytes = await res.Content.ReadAsByteArrayAsync(ct);
        return new TtsAudioResult(bytes, "audio/mpeg");
    }

    private async Task<TtsAudioResult?> SynthesizeAzureNeuralAsync(string text, CancellationToken ct)
    {
        var key = configuration["Speech:AzureTtsKey"];
        var region = configuration["Speech:AzureTtsRegion"];
        var voice = configuration["Speech:AzureTtsVoice"] ?? "en-GB-RyanNeural";

        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(region))
            return null;

        var escapedText = SecurityElement.Escape(text);
        var ssml = $"""
            <speak version='1.0' xml:lang='en-GB'>
              <voice xml:lang='en-GB' xml:gender='Male' name='{voice}'>{escapedText}</voice>
            </speak>
            """;

        using var req = new HttpRequestMessage(
            HttpMethod.Post,
            $"https://{region}.tts.speech.microsoft.com/cognitiveservices/v1");
        req.Headers.Add("Ocp-Apim-Subscription-Key", key);
        req.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-96kbitrate-mono-mp3");
        req.Headers.Add("User-Agent", "CobaltJarvisV2");
        req.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var res = await httpClient.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            logger.LogWarning("Azure Neural TTS failed with HTTP {Status}. Falling back to browser voice.", (int)res.StatusCode);
            return null;
        }

        var bytes = await res.Content.ReadAsByteArrayAsync(ct);
        return new TtsAudioResult(bytes, "audio/mpeg");
    }
}