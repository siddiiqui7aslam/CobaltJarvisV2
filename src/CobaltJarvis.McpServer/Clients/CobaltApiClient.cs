using System.Net.Http.Json;
using System.Text.Json;

namespace CobaltJarvis.McpServer.Clients;

public sealed class CobaltApiClient(HttpClient httpClient, ILogger<CobaltApiClient> logger)
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web);

    public async Task<string> GetAsync(string relativeUrl, string toolName, CancellationToken ct = default)
    {
        logger.LogInformation("MCP Gatekeeper invoking GET {Url} for tool {Tool}", relativeUrl, toolName);
        using var response = await httpClient.GetAsync(relativeUrl, ct);
        return await FormatResponseAsync(response, toolName, ct);
    }

    public async Task<string> PostAsync<TBody>(
        string relativeUrl, TBody body, string toolName, CancellationToken ct = default)
    {
        logger.LogInformation("MCP Gatekeeper invoking POST {Url} for tool {Tool}", relativeUrl, toolName);
        using var response = await httpClient.PostAsJsonAsync(relativeUrl, body, JsonOpts, ct);
        return await FormatResponseAsync(response, toolName, ct);
    }

    private async Task<string> FormatResponseAsync(
        HttpResponseMessage response, string toolName, CancellationToken ct)
    {
        var content = await response.Content.ReadAsStringAsync(ct);

        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning(
                "MCP tool {Tool} received HTTP {StatusCode} from Cobalt API.",
                toolName, (int)response.StatusCode);
        }

        return string.IsNullOrWhiteSpace(content)
            ? JsonSerializer.Serialize(new { success = response.IsSuccessStatusCode, statusCode = (int)response.StatusCode })
            : content;
    }
}