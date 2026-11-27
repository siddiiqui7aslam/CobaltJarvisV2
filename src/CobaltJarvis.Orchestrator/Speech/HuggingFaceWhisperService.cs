using System.Net.Http.Headers;
using System.Text.Json;

namespace CobaltJarvis.Orchestrator.Speech;

public interface ISpeechToTextService
{
    Task<string> TranscribeAsync(
        Stream audioStream,
        string? contentType,
        CancellationToken ct = default);
}

public sealed class HuggingFaceWhisperService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<HuggingFaceWhisperService> logger) : ISpeechToTextService
{
    private readonly string _hfToken = configuration["Speech:HfToken"]
        ?? throw new InvalidOperationException("Speech:HfToken is missing in Orchestrator user-secrets.");

    private readonly string _model = configuration["Speech:HfAsrModel"] ?? "openai/whisper-large-v3-turbo";

    public async Task<string> TranscribeAsync(
        Stream audioStream,
        string? contentType,
        CancellationToken ct = default)
    {
        var cleanMediaType = NormalizeAudioMimeType(contentType);

        using var buffer = new MemoryStream();
        await audioStream.CopyToAsync(buffer, ct);
        var audioBytes = buffer.ToArray();

        if (audioBytes.Length == 0)
        {
            throw new InvalidOperationException("Audio payload is empty.");
        }

        var endpoint = $"https://router.huggingface.co/hf-inference/models/{_model}";
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _hfToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var content = new ByteArrayContent(audioBytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(cleanMediaType);
        request.Content = content;

        using var response = await httpClient.SendAsync(request, ct);
        var rawJson = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("HF Whisper failed ({Status}): {Body}", (int)response.StatusCode, rawJson);
            throw new InvalidOperationException($"Speech recognition failed with HTTP {(int)response.StatusCode}.");
        }

        using var doc = JsonDocument.Parse(rawJson);
        if (doc.RootElement.TryGetProperty("text", out var textProp))
        {
            return textProp.GetString()?.Trim() ?? string.Empty;
        }

        return string.Empty;
    }

    private static string NormalizeAudioMimeType(string? rawContentType)
    {
        if (string.IsNullOrWhiteSpace(rawContentType))
            return "audio/webm";

        var baseType = rawContentType.Split(';')[0].Trim().ToLowerInvariant();
        return baseType is "application/octet-stream" or "" ? "audio/webm" : baseType;
    }
}