namespace CobaltJarvis.Shared.Contracts;

public sealed record MemberDto(
    int MemberId,
    string MemberName,
    string? Email,
    string? Phone,
    decimal Balance,
    string MembershipStatus,
    DateTime CreatedAt);

public sealed record RoomDto(
    int RoomId,
    string RoomName,
    bool IsActive);

public sealed record RoomSlotDto(
    int SlotId,
    int RoomId,
    string RoomName,
    DateOnly SlotDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string SlotStatus);

public sealed record BookingDto(
    int BookingId,
    int MemberId,
    string MemberName,
    int SlotId,
    string RoomName,
    DateOnly SlotDate,
    TimeOnly StartTime,
    TimeOnly EndTime,
    string BookingStatus,
    DateTime CreatedAt);

public sealed record PaymentRecordDto(
    int PaymentId,
    int MemberId,
    decimal Amount,
    string? PaymentMethod,
    string PaymentStatus,
    string? ReferenceNumber,
    DateTime CreatedAt);

public sealed record PosTransactionDto(
    int TransactionId,
    int MemberId,
    decimal Amount,
    string? TransactionType,
    string TransactionStatus,
    DateTime CreatedAt);

public sealed record MemberOverviewDto(
    MemberDto Member,
    IReadOnlyList<BookingDto> RecentBookings,
    IReadOnlyList<PaymentRecordDto> RecentPayments,
    IReadOnlyList<PosTransactionDto> RecentTransactions);