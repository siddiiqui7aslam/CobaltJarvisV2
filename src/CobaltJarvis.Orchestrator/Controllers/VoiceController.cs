using CobaltJarvis.Orchestrator.Agent;
using CobaltJarvis.Orchestrator.Speech;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Orchestrator.Controllers;

[ApiController]
[Route("api/voice")]
public sealed class VoiceController(
    ISpeechToTextService stt,
    ITextToSpeechService tts,
    IJarvisAgentService agent) : ControllerBase
{
    [HttpPost("command")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<ApiEnvelope<VoiceCommandResponseDto>>> ProcessVoiceCommand(
        IFormFile audio,
        [FromForm] Guid? sessionId = null,
        [FromForm] string? staffUserId = null,
        CancellationToken ct = default)
    {
        if (audio is null || audio.Length == 0)
        {
            return BadRequest(new ApiEnvelope<VoiceCommandResponseDto>(
                false, null, "EMPTY_AUDIO", "No audio recording was received."));
        }

        await using var stream = audio.OpenReadStream();
        var transcript = await stt.TranscribeAsync(stream, audio.ContentType, ct);

        if (string.IsNullOrWhiteSpace(transcript))
        {
            return UnprocessableEntity(new ApiEnvelope<VoiceCommandResponseDto>(
                false, null, "NO_SPEECH_DETECTED", "I did not catch that, Sir. Could you kindly repeat your request?"));
        }

        var chatReply = await agent.HandleMessageAsync(new ChatRequest(transcript, sessionId, staffUserId), ct);
        var ttsAudio = await tts.SynthesizeAsync(chatReply.Reply, ct);

        var dto = new VoiceCommandResponseDto(
            SessionId: chatReply.SessionId,
            Transcript: transcript,
            Reply: chatReply.Reply,
            AudioBase64: ttsAudio is null ? null : Convert.ToBase64String(ttsAudio.AudioBytes),
            AudioContentType: ttsAudio?.ContentType,
            TimestampUtc: chatReply.TimestampUtc);

        return Ok(new ApiEnvelope<VoiceCommandResponseDto>(true, dto));
    }

    [HttpPost("speak")]
    public async Task<IActionResult> Speak([FromBody] SpeakRequest request, CancellationToken ct = default)
    {
        var result = await tts.SynthesizeAsync(request.Text, ct);
        return result is null ? NoContent() : File(result.AudioBytes, result.ContentType);
    }
}