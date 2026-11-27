namespace CobaltJarvis.McpServer.Clients;

public sealed class CobaltServiceAuthHandler(
    IConfiguration configuration,
    IHttpContextAccessor httpContextAccessor) : DelegatingHandler
{
    private readonly string _serviceKey = configuration["InternalAuth:ServiceApiKey"]
        ?? throw new InvalidOperationException("InternalAuth:ServiceApiKey is missing in McpServer user-secrets.");

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        var staffUserId = httpContext?.Request.Headers["X-Staff-User-Id"].FirstOrDefault();

        if (string.IsNullOrWhiteSpace(staffUserId))
        {
            throw new UnauthorizedAccessException("MCP tool invocation rejected: missing X-Staff-User-Id header.");
        }

        var correlationId = httpContext?.Request.Headers["X-Correlation-Id"].FirstOrDefault()
            ?? httpContext?.TraceIdentifier
            ?? Guid.NewGuid().ToString("N");

        request.Headers.Remove("X-Cobalt-Service-Key");
        request.Headers.Add("X-Cobalt-Service-Key", _serviceKey);

        request.Headers.Remove("X-Staff-User-Id");
        request.Headers.Add("X-Staff-User-Id", staffUserId);

        request.Headers.Remove("X-Correlation-Id");
        request.Headers.Add("X-Correlation-Id", correlationId);

        return base.SendAsync(request, cancellationToken);
    }
}