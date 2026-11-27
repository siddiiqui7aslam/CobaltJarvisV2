using CobaltJarvis.Api.Data;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Api.Controllers;

[ApiController]
[Route("api/members")]
public sealed class MembersController(ICobaltReadRepository readRepo) : ControllerBase
{
    [HttpGet("search")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<MemberDto>>>> Search(
        [FromQuery] string q, [FromQuery] int limit = 10, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(q))
        {
            return BadRequest(new ApiEnvelope<IReadOnlyList<MemberDto>>(false, null, "INVALID_QUERY", "Search query is required."));
        }

        var members = await readRepo.SearchMembersAsync(q, limit, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<MemberDto>>(true, members));
    }

    [HttpGet("{memberId:int}")]
    public async Task<ActionResult<ApiEnvelope<MemberOverviewDto>>> GetOverview(
        int memberId, CancellationToken ct = default)
    {
        var member = await readRepo.GetMemberByIdAsync(memberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<MemberOverviewDto>(false, null, "MEMBER_NOT_FOUND", $"Member {memberId} was not found."));
        }

        var bookings = await readRepo.GetBookingsByMemberAsync(memberId, ct);
        var payments = await readRepo.GetMemberPaymentsAsync(memberId, 10, ct);
        var txns = await readRepo.GetMemberTransactionsAsync(memberId, 10, ct);

        return Ok(new ApiEnvelope<MemberOverviewDto>(
            true,
            new MemberOverviewDto(member, bookings, payments, txns)));
    }
}