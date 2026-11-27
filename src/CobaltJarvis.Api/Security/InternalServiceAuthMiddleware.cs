using System.Security.Cryptography;
using System.Text;

namespace CobaltJarvis.Api.Security;

public static class CobaltHeaders
{
    public const string ServiceApiKey = "X-Cobalt-Service-Key";
    public const string StaffUserId = "X-Staff-User-Id";
    public const string CorrelationId = "X-Correlation-Id";
}

public sealed class StaffRequestContext
{
    public string StaffUserId { get; set; } = string.Empty;
    public string CorrelationId { get; set; } = string.Empty;
}

public sealed class InternalServiceAuthMiddleware(
    RequestDelegate next,
    IConfiguration configuration,
    ILogger<InternalServiceAuthMiddleware> logger)
{
    private readonly byte[] _expectedKeyBytes = Encoding.UTF8.GetBytes(
        configuration["InternalAuth:ServiceApiKey"]
        ?? throw new InvalidOperationException(
            "InternalAuth:ServiceApiKey is missing. Configure it with dotnet user-secrets."));

    public async Task InvokeAsync(HttpContext context, StaffRequestContext staffContext)
    {
        if (context.Request.Path.StartsWithSegments("/health"))
        {
            await next(context);
            return;
        }

        if (!context.Request.Headers.TryGetValue(CobaltHeaders.ServiceApiKey, out var providedKey) ||
            string.IsNullOrWhiteSpace(providedKey))
        {
            logger.LogWarning("Rejected unauthenticated request to {Path}", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { error = "Missing service credentials." });
            return;
        }

        var providedBytes = Encoding.UTF8.GetBytes(providedKey.ToString());
        if (providedBytes.Length != _expectedKeyBytes.Length ||
            !CryptographicOperations.FixedTimeEquals(providedBytes, _expectedKeyBytes))
        {
            logger.LogWarning("Rejected request with invalid service key to {Path}", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { error = "Invalid service credentials." });
            return;
        }

        var staffUserId = context.Request.Headers[CobaltHeaders.StaffUserId].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(staffUserId))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(new { error = "X-Staff-User-Id header is required." });
            return;
        }

        staffContext.StaffUserId = staffUserId.Trim();
        staffContext.CorrelationId = context.Request.Headers[CobaltHeaders.CorrelationId].FirstOrDefault()
            ?? context.TraceIdentifier;

        await next(context);
    }
}