using System.ComponentModel;
using System.Text.Json;
using CobaltJarvis.McpServer.Clients;
using CobaltJarvis.Shared.Contracts;
using ModelContextProtocol.Server;

namespace CobaltJarvis.McpServer.Tools;

[McpServerToolType]
public sealed class CobaltTools(CobaltApiClient api)
{
    // --- MEMBERSHIP ---

    [McpServerTool(Name = "search_members")]
    [Description("Search Cobalt club members by partial name, email, or phone number.")]
    public Task<string> SearchMembersAsync(
        [Description("Name, email, or phone fragment to search for.")] string query,
        [Description("Maximum results to return (1-25).")] int limit = 10,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return Task.FromResult(Error("INVALID_ARGUMENT", "Search query cannot be empty."));

        var safeLimit = Math.Clamp(limit, 1, 25);
        return api.GetAsync($"api/members/search?q={Uri.EscapeDataString(query.Trim())}&limit={safeLimit}", "search_members", ct);
    }

    [McpServerTool(Name = "get_member_overview")]
    [Description("Retrieve a member's full profile, membership status, outstanding balance, recent bookings, payments, and POS transactions.")]
    public Task<string> GetMemberOverviewAsync(
        [Description("Exact integer MemberID.")] int memberId,
        CancellationToken ct = default)
    {
        if (memberId <= 0)
            return Task.FromResult(Error("INVALID_ARGUMENT", "memberId must be a positive integer."));

        return api.GetAsync($"api/members/{memberId}", "get_member_overview", ct);
    }

    // --- ROOMS ---

    [McpServerTool(Name = "list_rooms")]
    [Description("List club rooms registered in Cobalt.")]
    public Task<string> ListRoomsAsync(
        [Description("True to return only active rooms.")] bool activeOnly = true,
        CancellationToken ct = default) =>
        api.GetAsync($"api/rooms?activeOnly={activeOnly.ToString().ToLowerInvariant()}", "list_rooms", ct);

    [McpServerTool(Name = "check_room_availability")]
    [Description("Check which club rooms are available for a given date and time window.")]
    public Task<string> CheckRoomAvailabilityAsync(
        [Description("Date in YYYY-MM-DD format.")] string slotDate,
        [Description("Start time in HH:mm format (24-hour).")] string startTime,
        [Description("End time in HH:mm format (24-hour).")] string endTime,
        CancellationToken ct = default)
    {
        if (!DateOnly.TryParse(slotDate, out var d) ||
            !TimeOnly.TryParse(startTime, out var s) ||
            !TimeOnly.TryParse(endTime, out var e) ||
            e <= s)
        {
            return Task.FromResult(Error("INVALID_ARGUMENT", "Provide valid slotDate (YYYY-MM-DD), startTime (HH:mm), and endTime (HH:mm > startTime)."));
        }

        return api.GetAsync(
            $"api/rooms/availability?slotDate={d:yyyy-MM-dd}&startTime={s:HH:mm}&endTime={e:HH:mm}",
            "check_room_availability", ct);
    }

    // --- BOOKINGS (TWO-PHASE CONFIRMATION) ---

    [McpServerTool(Name = "get_member_bookings")]
    [Description("Retrieve all room bookings for a specific member.")]
    public Task<string> GetMemberBookingsAsync(
        [Description("Exact integer MemberID.")] int memberId,
        CancellationToken ct = default) =>
        memberId <= 0
            ? Task.FromResult(Error("INVALID_ARGUMENT", "memberId must be a positive integer."))
            : api.GetAsync($"api/bookings/member/{memberId}", "get_member_bookings", ct);

    [McpServerTool(Name = "prepare_room_booking")]
    [Description("Validate business rules and prepare a room booking. Returns a confirmationToken; NEVER commit until the staff member explicitly confirms.")]
    public Task<string> PrepareRoomBookingAsync(
        [Description("Exact integer MemberID.")] int memberId,
        [Description("Exact RoomName from list_rooms or check_room_availability.")] string roomName,
        [Description("Date in YYYY-MM-DD format.")] string slotDate,
        [Description("Start time in HH:mm format (24-hour).")] string startTime,
        [Description("End time in HH:mm format (24-hour).")] string endTime,
        CancellationToken ct = default)
    {
        if (memberId <= 0 || string.IsNullOrWhiteSpace(roomName) ||
            !DateOnly.TryParse(slotDate, out var d) ||
            !TimeOnly.TryParse(startTime, out var s) ||
            !TimeOnly.TryParse(endTime, out var e) || e <= s)
        {
            return Task.FromResult(Error("INVALID_ARGUMENT", "Invalid memberId, roomName, date, or time range."));
        }

        return api.PostAsync(
            "api/bookings/prepare",
            new PrepareBookRoomRequest(memberId, roomName.Trim(), d, s, e),
            "prepare_room_booking", ct);
    }

    [McpServerTool(Name = "commit_room_booking")]
    [Description("Commit a previously prepared room booking ONLY AFTER the staff member has explicitly confirmed.")]
    public Task<string> CommitRoomBookingAsync(
        [Description("Confirmation token returned by prepare_room_booking.")] string confirmationToken,
        CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(confirmationToken)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "confirmationToken is required."))
            : api.PostAsync("api/bookings/commit", new CommitConfirmationRequest(confirmationToken.Trim()), "commit_room_booking", ct);

    [McpServerTool(Name = "prepare_cancel_booking")]
    [Description("Prepare cancellation of an existing booking. Returns a confirmationToken; NEVER commit until the staff member explicitly confirms.")]
    public Task<string> PrepareCancelBookingAsync(
        [Description("Exact integer BookingID.")] int bookingId,
        CancellationToken ct = default) =>
        bookingId <= 0
            ? Task.FromResult(Error("INVALID_ARGUMENT", "bookingId must be a positive integer."))
            : api.PostAsync("api/bookings/cancel/prepare", new PrepareCancelBookingRequest(bookingId), "prepare_cancel_booking", ct);

    [McpServerTool(Name = "commit_cancel_booking")]
    [Description("Commit a prepared booking cancellation ONLY AFTER the staff member has explicitly confirmed.")]
    public Task<string> CommitCancelBookingAsync(
        [Description("Confirmation token returned by prepare_cancel_booking.")] string confirmationToken,
        CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(confirmationToken)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "confirmationToken is required."))
            : api.PostAsync("api/bookings/cancel/commit", new CommitConfirmationRequest(confirmationToken.Trim()), "commit_cancel_booking", ct);

    // --- PAYMENTS & POS (TWO-PHASE CONFIRMATION) ---

    [McpServerTool(Name = "get_member_payments")]
    [Description("Retrieve payment history for a member.")]
    public Task<string> GetMemberPaymentsAsync(
        [Description("Exact integer MemberID.")] int memberId,
        CancellationToken ct = default) =>
        memberId <= 0
            ? Task.FromResult(Error("INVALID_ARGUMENT", "memberId must be a positive integer."))
            : api.GetAsync($"api/payments/member/{memberId}", "get_member_payments", ct);

    [McpServerTool(Name = "prepare_payment")]
    [Description("Prepare a member payment entry. Returns a confirmationToken; requires explicit staff confirmation before commit.")]
    public Task<string> PreparePaymentAsync(
        [Description("Exact integer MemberID.")] int memberId,
        [Description("Positive payment amount.")] decimal amount,
        [Description("Payment method, e.g. Card, Cash, ACH, Check.")] string paymentMethod,
        CancellationToken ct = default) =>
        memberId <= 0 || amount <= 0 || string.IsNullOrWhiteSpace(paymentMethod)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "Provide valid memberId, positive amount, and paymentMethod."))
            : api.PostAsync("api/payments/prepare", new PreparePaymentRequest(memberId, amount, paymentMethod.Trim()), "prepare_payment", ct);

    [McpServerTool(Name = "commit_payment")]
    [Description("Commit a prepared payment ONLY AFTER explicit staff confirmation.")]
    public Task<string> CommitPaymentAsync(
        [Description("Confirmation token returned by prepare_payment.")] string confirmationToken,
        CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(confirmationToken)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "confirmationToken is required."))
            : api.PostAsync("api/payments/commit", new CommitConfirmationRequest(confirmationToken.Trim()), "commit_payment", ct);

    [McpServerTool(Name = "get_member_pos_transactions")]
    [Description("Retrieve POS transaction history for a member.")]
    public Task<string> GetMemberPosTransactionsAsync(
        [Description("Exact integer MemberID.")] int memberId,
        CancellationToken ct = default) =>
        memberId <= 0
            ? Task.FromResult(Error("INVALID_ARGUMENT", "memberId must be a positive integer."))
            : api.GetAsync($"api/pos/member/{memberId}", "get_member_pos_transactions", ct);

    [McpServerTool(Name = "prepare_pos_charge")]
    [Description("Validate member eligibility and prepare a POS charge. Returns a confirmationToken; requires explicit staff confirmation before commit.")]
    public Task<string> PreparePosChargeAsync(
        [Description("Exact integer MemberID.")] int memberId,
        [Description("Positive charge amount.")] decimal amount,
        [Description("POS transaction category, e.g. Dining, ProShop, Bar.")] string transactionType,
        CancellationToken ct = default) =>
        memberId <= 0 || amount <= 0 || string.IsNullOrWhiteSpace(transactionType)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "Provide valid memberId, positive amount, and transactionType."))
            : api.PostAsync("api/pos/charges/prepare", new PreparePosChargeRequest(memberId, amount, transactionType.Trim()), "prepare_pos_charge", ct);

    [McpServerTool(Name = "commit_pos_charge")]
    [Description("Commit a prepared POS charge ONLY AFTER explicit staff confirmation.")]
    public Task<string> CommitPosChargeAsync(
        [Description("Confirmation token returned by prepare_pos_charge.")] string confirmationToken,
        CancellationToken ct = default) =>
        string.IsNullOrWhiteSpace(confirmationToken)
            ? Task.FromResult(Error("INVALID_ARGUMENT", "confirmationToken is required."))
            : api.PostAsync("api/pos/charges/commit", new CommitConfirmationRequest(confirmationToken.Trim()), "commit_pos_charge", ct);

    private static string Error(string code, string message) =>
        JsonSerializer.Serialize(new { success = false, errorCode = code, message });
}