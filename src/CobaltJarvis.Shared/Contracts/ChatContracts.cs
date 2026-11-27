namespace CobaltJarvis.Shared.Contracts;

public sealed record ChatRequest(
    string Message,
    Guid? SessionId = null,
    string? StaffUserId = null);

public sealed record ChatResponseDto(
    Guid SessionId,
    string Reply,
    DateTimeOffset TimestampUtc);