using CobaltJarvis.Api.Data;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Api.Controllers;

[ApiController]
[Route("api/rooms")]
public sealed class RoomsController(
    ICobaltReadRepository readRepo,
    ICobaltCommandRepository commandRepo) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<RoomDto>>>> List(
        [FromQuery] bool activeOnly = true, CancellationToken ct = default)
    {
        var rooms = await readRepo.GetRoomsAsync(activeOnly, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<RoomDto>>(true, rooms));
    }

    [HttpGet("availability")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<Dictionary<string, object?>>>>> CheckAvailability(
        [FromQuery] DateOnly slotDate,
        [FromQuery] TimeOnly startTime,
        [FromQuery] TimeOnly endTime,
        CancellationToken ct = default)
    {
        if (endTime <= startTime)
        {
            return BadRequest(new ApiEnvelope<IReadOnlyList<Dictionary<string, object?>>>(
                false, null, "INVALID_TIME_RANGE", "EndTime must be later than StartTime."));
        }

        var availability = await commandRepo.CheckRoomAvailabilityAsync(slotDate, startTime, endTime, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<Dictionary<string, object?>>>(true, availability));
    }
}