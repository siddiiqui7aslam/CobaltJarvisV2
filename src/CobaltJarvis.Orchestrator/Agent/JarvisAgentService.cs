using CobaltJarvis.Orchestrator.State;
using CobaltJarvis.Shared.Contracts;
using Microsoft.Extensions.AI;
using ModelContextProtocol.Client;

namespace CobaltJarvis.Orchestrator.Agent;

public interface IJarvisAgentService
{
    Task<ChatResponseDto> HandleMessageAsync(ChatRequest request, CancellationToken ct = default);
}

public sealed class JarvisAgentService(
    IChatClient chatClient,
    IConversationStore conversationStore,
    IConfiguration configuration,
    ILogger<JarvisAgentService> logger) : IJarvisAgentService
{
    private readonly string _mcpServerUrl = configuration["Mcp:ServerUrl"]
        ?? throw new InvalidOperationException("Mcp:ServerUrl is missing in Orchestrator user-secrets.");

    private readonly string _defaultUserId = configuration["Jarvis:DefaultUserId"] ?? "local-user";

    public async Task<ChatResponseDto> HandleMessageAsync(ChatRequest request, CancellationToken ct = default)
    {
        var sessionId = request.SessionId ?? Guid.NewGuid();
        var staffUserId = string.IsNullOrWhiteSpace(request.StaffUserId)
            ? _defaultUserId
            : request.StaffUserId.Trim();
        var correlationId = Guid.NewGuid().ToString("N");

        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri(_mcpServerUrl),
            AdditionalHeaders = new Dictionary<string, string>
            {
                ["X-Staff-User-Id"] = staffUserId,
                ["X-Correlation-Id"] = correlationId
            }
        });

        await using var mcpClient = await McpClient.CreateAsync(transport, cancellationToken: ct);
        var mcpTools = await mcpClient.ListToolsAsync(cancellationToken: ct);

        var history = conversationStore.GetOrCreateHistory(sessionId);
        List<ChatMessage> promptMessages;

        lock (history)
        {
            promptMessages =
            [
                new ChatMessage(ChatRole.System, JarvisSystemPrompt.Build(DateTime.Now)),
                .. history,
                new ChatMessage(ChatRole.User, request.Message.Trim())
            ];
        }

        var chatOptions = new ChatOptions
        {
            Temperature = 0.2f,
            Tools = [.. mcpTools]
        };

        logger.LogInformation(
            "Dispatching turn for Session {SessionId}, Staff {StaffUser}, Tools={ToolCount}",
            sessionId, staffUserId, mcpTools.Count);

        var response = await chatClient.GetResponseAsync(promptMessages, chatOptions, ct);
        var replyText = string.IsNullOrWhiteSpace(response.Text)
            ? "My apologies, Sir. I was unable to formulate a response."
            : response.Text.Trim();

        lock (history)
        {
            history.Add(new ChatMessage(ChatRole.User, request.Message.Trim()));
            // Preserve tool/assistant context returned by the turn (including confirmation tokens)
            foreach (var msg in response.Messages)
            {
                history.Add(msg);
            }
        }

        conversationStore.TrimIfNeeded(sessionId);

        return new ChatResponseDto(sessionId, replyText, DateTimeOffset.UtcNow);
    }
}