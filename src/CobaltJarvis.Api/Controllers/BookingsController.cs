using CobaltJarvis.Api.Data;
using CobaltJarvis.Api.Security;
using CobaltJarvis.Api.Services;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Api.Controllers;

[ApiController]
[Route("api/bookings")]
public sealed class BookingsController(
    ICobaltReadRepository readRepo,
    ICobaltCommandRepository commandRepo,
    ICobaltBusinessRulesService rules,
    IConfirmationTokenService confirmations,
    StaffRequestContext staffContext,
    ILogger<BookingsController> logger) : ControllerBase
{
    private const string ActionBookRoom = "BOOK_ROOM";
    private const string ActionCancelBooking = "CANCEL_BOOKING";

    [HttpGet("member/{memberId:int}")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<BookingDto>>>> GetByMember(
        int memberId, CancellationToken ct = default)
    {
        var bookings = await readRepo.GetBookingsByMemberAsync(memberId, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<BookingDto>>(true, bookings));
    }

    [HttpGet("{bookingId:int}")]
    public async Task<ActionResult<ApiEnvelope<BookingDto>>> GetById(
        int bookingId, CancellationToken ct = default)
    {
        var booking = await readRepo.GetBookingByIdAsync(bookingId, ct);
        return booking is null
            ? NotFound(new ApiEnvelope<BookingDto>(false, null, "BOOKING_NOT_FOUND", $"Booking {bookingId} was not found."))
            : Ok(new ApiEnvelope<BookingDto>(true, booking));
    }

    [HttpPost("prepare")]
    public async Task<ActionResult<ApiEnvelope<ConfirmationChallengeDto>>> PrepareBookRoom(
        [FromBody] PrepareBookRoomRequest request, CancellationToken ct = default)
    {
        if (request.EndTime <= request.StartTime)
        {
            return BadRequest(new ApiEnvelope<ConfirmationChallengeDto>(false, null, "INVALID_TIME_RANGE", "EndTime must be later than StartTime."));
        }

        var member = await readRepo.GetMemberByIdAsync(request.MemberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<ConfirmationChallengeDto>(false, null, "MEMBER_NOT_FOUND", $"Member {request.MemberId} was not found."));
        }

        var check = rules.ValidateMemberCanBookRoom(member);
        if (!check.Allowed)
        {
            return UnprocessableEntity(new ApiEnvelope<ConfirmationChallengeDto>(false, null, check.ErrorCode, check.Reason));
        }
        var availability = await commandRepo.CheckRoomAvailabilityAsync(
            request.SlotDate, request.StartTime, request.EndTime, ct);

        var matchingRoom = availability.FirstOrDefault(r =>
            r.TryGetValue("RoomName", out var name) &&
            string.Equals(name?.ToString(), request.RoomName.Trim(), StringComparison.OrdinalIgnoreCase));

        if (matchingRoom is null)
        {
            return NotFound(new ApiEnvelope<ConfirmationChallengeDto>(
                false, null, "ROOM_NOT_FOUND", $"Active room '{request.RoomName}' was not found."));
        }

        var roomStatus = matchingRoom.TryGetValue("AvailabilityStatus", out var st) ? st?.ToString() : null;
        if (!string.Equals(roomStatus, "Available", StringComparison.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ApiEnvelope<ConfirmationChallengeDto>(
                false, null, "ROOM_UNAVAILABLE",
                $"Room '{request.RoomName}' is not available ({roomStatus ?? "Booked"}) for {request.SlotDate:yyyy-MM-dd} {request.StartTime:HH:mm}-{request.EndTime:HH:mm}."));
        }

        var summary = $"Book '{request.RoomName}' for {member.MemberName} on {request.SlotDate:yyyy-MM-dd} from {request.StartTime:HH:mm} to {request.EndTime:HH:mm}.";
        var details = new Dictionary<string, string>
        {
            ["Member"] = $"{member.MemberName} (ID {member.MemberId})",
            ["Room"] = request.RoomName,
            ["Date"] = request.SlotDate.ToString("yyyy-MM-dd"),
            ["Time"] = $"{request.StartTime:HH:mm} - {request.EndTime:HH:mm}"
        };

        var challenge = confirmations.CreateChallenge(staffContext.StaffUserId, ActionBookRoom, request, summary, details);
        return Ok(new ApiEnvelope<ConfirmationChallengeDto>(true, challenge));
    }

    [HttpPost("commit")]
    public async Task<ActionResult<ApiEnvelope<StoredProcExecutionResult>>> CommitBookRoom(
        [FromBody] CommitConfirmationRequest request, CancellationToken ct = default)
    {
        if (!confirmations.TryConsume<PrepareBookRoomRequest>(
                request.ConfirmationToken, staffContext.StaffUserId, ActionBookRoom, out var payload, out var reason) ||
            payload is null)
        {
            return BadRequest(new ApiEnvelope<StoredProcExecutionResult>(false, null, "INVALID_CONFIRMATION", reason));
        }

        // Re-validate member status & dues immediately before writing to SQL Server
        var member = await readRepo.GetMemberByIdAsync(payload.MemberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<StoredProcExecutionResult>(false, null, "MEMBER_NOT_FOUND", "Member no longer exists."));
        }

        var check = rules.ValidateMemberCanBookRoom(member);
        if (!check.Allowed)
        {
            return UnprocessableEntity(new ApiEnvelope<StoredProcExecutionResult>(false, null, check.ErrorCode, check.Reason));
        }

        var result = await commandRepo.BookRoomAsync(payload, ct);
        logger.LogInformation(
            "Staff {StaffUser} committed BOOK_ROOM for Member {MemberId}, Room {RoomName}. Succeeded={Succeeded}",
            staffContext.StaffUserId, payload.MemberId, payload.RoomName, result.Succeeded);

        return result.Succeeded
            ? Ok(new ApiEnvelope<StoredProcExecutionResult>(true, result))
            : UnprocessableEntity(new ApiEnvelope<StoredProcExecutionResult>(false, result, "BOOKING_FAILED", result.Message));
    }

    [HttpPost("cancel/prepare")]
    public async Task<ActionResult<ApiEnvelope<ConfirmationChallengeDto>>> PrepareCancel(
        [FromBody] PrepareCancelBookingRequest request, CancellationToken ct = default)
    {
        var booking = await readRepo.GetBookingByIdAsync(request.BookingId, ct);
        if (booking is null)
        {
            return NotFound(new ApiEnvelope<ConfirmationChallengeDto>(false, null, "BOOKING_NOT_FOUND", $"Booking {request.BookingId} was not found."));
        }
        if (!string.Equals(booking.BookingStatus, "Confirmed", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(booking.BookingStatus, "Booked", StringComparison.OrdinalIgnoreCase))
        {
            return UnprocessableEntity(new ApiEnvelope<ConfirmationChallengeDto>(
                false, null, "BOOKING_NOT_ACTIVE",
                $"Booking #{booking.BookingId} has status '{booking.BookingStatus}' and cannot be cancelled."));
        }
        var summary = $"Cancel Booking #{booking.BookingId} for {booking.MemberName} ({booking.RoomName} on {booking.SlotDate:yyyy-MM-dd} {booking.StartTime:HH:mm}-{booking.EndTime:HH:mm}).";
        var details = new Dictionary<string, string>
        {
            ["BookingId"] = booking.BookingId.ToString(),
            ["Member"] = booking.MemberName,
            ["Room"] = booking.RoomName,
            ["Date"] = booking.SlotDate.ToString("yyyy-MM-dd"),
            ["CurrentStatus"] = booking.BookingStatus
        };

        var challenge = confirmations.CreateChallenge(staffContext.StaffUserId, ActionCancelBooking, request, summary, details);
        return Ok(new ApiEnvelope<ConfirmationChallengeDto>(true, challenge));
    }

    [HttpPost("cancel/commit")]
    public async Task<ActionResult<ApiEnvelope<StoredProcExecutionResult>>> CommitCancel(
        [FromBody] CommitConfirmationRequest request, CancellationToken ct = default)
    {
        if (!confirmations.TryConsume<PrepareCancelBookingRequest>(
                request.ConfirmationToken, staffContext.StaffUserId, ActionCancelBooking, out var payload, out var reason) ||
            payload is null)
        {
            return BadRequest(new ApiEnvelope<StoredProcExecutionResult>(false, null, "INVALID_CONFIRMATION", reason));
        }

        var result = await commandRepo.CancelBookingAsync(payload.BookingId, ct);
        logger.LogInformation(
            "Staff {StaffUser} committed CANCEL_BOOKING for Booking {BookingId}. Succeeded={Succeeded}",
            staffContext.StaffUserId, payload.BookingId, result.Succeeded);

        return result.Succeeded
            ? Ok(new ApiEnvelope<StoredProcExecutionResult>(true, result))
            : UnprocessableEntity(new ApiEnvelope<StoredProcExecutionResult>(false, result, "CANCEL_FAILED", result.Message));
    }
}