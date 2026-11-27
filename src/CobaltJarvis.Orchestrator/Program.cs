using CobaltJarvis.Orchestrator.Agent;
using CobaltJarvis.Orchestrator.State;
using CobaltJarvis.Orchestrator.Speech;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddCors(options =>
{
    options.AddPolicy("WebClient", policy =>
        policy.WithOrigins("http://localhost:5173", "https://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials());
});

builder.Services.AddSingleton(sp => LlmClientFactory.Create(sp.GetRequiredService<IConfiguration>()));
builder.Services.AddSingleton<IConversationStore, InMemoryConversationStore>();
builder.Services.AddScoped<IJarvisAgentService, JarvisAgentService>();
builder.Services.AddHttpClient<ISpeechToTextService, HuggingFaceWhisperService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(45);
});

builder.Services.AddHttpClient<ITextToSpeechService, ConfigurableNeuralTtsService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(30);
});


var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseCors("WebClient");

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "CobaltJarvis.Orchestrator" }));
app.MapControllers();

app.Run();