namespace CobaltJarvis.Shared.Contracts;

public sealed record TranscriptionResponseDto(string Text);

public sealed record SpeakRequest(string Text);

public sealed record VoiceCommandResponseDto(
    Guid SessionId,
    string Transcript,
    string Reply,
    string? AudioBase64,
    string? AudioContentType,
    DateTimeOffset TimestampUtc);