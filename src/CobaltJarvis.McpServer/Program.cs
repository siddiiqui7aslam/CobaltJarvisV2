using CobaltJarvis.McpServer.Clients;
using ModelContextProtocol.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<CobaltServiceAuthHandler>();

builder.Services.AddHttpClient<CobaltApiClient>(client =>
{
    var baseUrl = builder.Configuration["CobaltApi:BaseUrl"]
        ?? throw new InvalidOperationException("CobaltApi:BaseUrl is missing in McpServer user-secrets.");
    client.BaseAddress = new Uri(baseUrl.EndsWith('/') ? baseUrl : baseUrl + "/");
    client.Timeout = TimeSpan.FromSeconds(15);
})
.AddHttpMessageHandler<CobaltServiceAuthHandler>();

builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

var app = builder.Build();

app.UseHttpsRedirection();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "CobaltJarvis.McpServer" }));
app.MapMcp("/mcp");

app.Run();