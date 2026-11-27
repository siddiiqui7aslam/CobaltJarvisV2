using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace CobaltJarvis.Orchestrator.Agent;

public static class LlmClientFactory
{
    public static IChatClient Create(IConfiguration configuration)
    {
        var apiKey = configuration["Llm:ApiKey"]
            ?? throw new InvalidOperationException("Llm:ApiKey is missing. Set it via dotnet user-secrets.");
        var baseUrl = configuration["Llm:BaseUrl"] ?? "https://api.groq.com/openai/v1";
        var model = configuration["Llm:Model"] ?? "openai/gpt-oss-120b";

        var openAiClient = new OpenAIClient(
            new ApiKeyCredential(apiKey),
            new OpenAIClientOptions { Endpoint = new Uri(baseUrl) });

        return openAiClient
            .GetChatClient(model)
            .AsIChatClient()
            .AsBuilder()
            .UseFunctionInvocation()
            .Build();
    }
}