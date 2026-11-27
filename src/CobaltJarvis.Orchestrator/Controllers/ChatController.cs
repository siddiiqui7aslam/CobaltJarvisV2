using CobaltJarvis.Orchestrator.Agent;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Orchestrator.Controllers;

[ApiController]
[Route("api/chat")]
public sealed class ChatController(IJarvisAgentService agentService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<ApiEnvelope<ChatResponseDto>>> Send(
        [FromBody] ChatRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new ApiEnvelope<ChatResponseDto>(
                false, null, "EMPTY_MESSAGE", "Please provide a message for JARVIS."));
        }

        var reply = await agentService.HandleMessageAsync(request, ct);
        return Ok(new ApiEnvelope<ChatResponseDto>(true, reply));
    }
}