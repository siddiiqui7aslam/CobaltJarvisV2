namespace CobaltJarvis.Shared.Contracts;

public sealed record ApiEnvelope<T>(
    bool Success,
    T? Data,
    string? ErrorCode = null,
    string? Message = null);

public sealed record PrepareBookRoomRequest(
    int MemberId,
    string RoomName,
    DateOnly SlotDate,
    TimeOnly StartTime,
    TimeOnly EndTime);

public sealed record PrepareCancelBookingRequest(
    int BookingId);

public sealed record PreparePosChargeRequest(
    int MemberId,
    decimal Amount,
    string TransactionType);

public sealed record PreparePaymentRequest(
    int MemberId,
    decimal Amount,
    string PaymentMethod);

public sealed record ConfirmationChallengeDto(
    string ConfirmationToken,
    string ActionType,
    string SummaryForStaff,
    DateTimeOffset ExpiresAtUtc,
    IReadOnlyDictionary<string, string> Details);

public sealed record CommitConfirmationRequest(
    string ConfirmationToken);