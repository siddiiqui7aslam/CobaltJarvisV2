using CobaltJarvis.Api.Data;
using CobaltJarvis.Api.Security;
using CobaltJarvis.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

// Request context & security
builder.Services.AddScoped<StaffRequestContext>();

// Database & repositories
builder.Services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
builder.Services.AddScoped<ICobaltReadRepository, CobaltReadRepository>();
builder.Services.AddScoped<ICobaltCommandRepository, CobaltCommandRepository>();

// Business rules & two-phase confirmation
builder.Services.AddSingleton<IConfirmationTokenService, InMemoryConfirmationTokenService>();
builder.Services.AddScoped<ICobaltBusinessRulesService, CobaltBusinessRulesService>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseMiddleware<InternalServiceAuthMiddleware>();

app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "CobaltJarvis.Api" }));
app.MapControllers();

app.Run();