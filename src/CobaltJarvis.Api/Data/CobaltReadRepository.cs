using System.Data;
using CobaltJarvis.Shared.Contracts;
using Microsoft.Data.SqlClient;

namespace CobaltJarvis.Api.Data;

public interface ICobaltReadRepository
{
    Task<IReadOnlyList<MemberDto>> SearchMembersAsync(string query, int limit = 10, CancellationToken ct = default);
    Task<MemberDto?> GetMemberByIdAsync(int memberId, CancellationToken ct = default);
    Task<IReadOnlyList<PaymentRecordDto>> GetMemberPaymentsAsync(int memberId, int limit = 20, CancellationToken ct = default);
    Task<IReadOnlyList<PosTransactionDto>> GetMemberTransactionsAsync(int memberId, int limit = 20, CancellationToken ct = default);
    Task<IReadOnlyList<RoomDto>> GetRoomsAsync(bool activeOnly = true, CancellationToken ct = default);
    Task<IReadOnlyList<BookingDto>> GetBookingsByMemberAsync(int memberId, CancellationToken ct = default);
    Task<BookingDto?> GetBookingByIdAsync(int bookingId, CancellationToken ct = default);
}

public sealed class CobaltReadRepository(ISqlConnectionFactory connectionFactory) : ICobaltReadRepository
{
    public async Task<IReadOnlyList<MemberDto>> SearchMembersAsync(
        string query, int limit = 10, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (@Limit)
                MemberID, MemberName, Email, Phone, Balance, MembershipStatus, CreatedAt
            FROM dbo.Members
            WHERE MemberName LIKE @Pattern
               OR Email LIKE @Pattern
               OR Phone LIKE @Pattern
            ORDER BY MemberName ASC;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@Limit", SqlDbType.Int).Value = Math.Clamp(limit, 1, 50);
        cmd.Parameters.Add("@Pattern", SqlDbType.NVarChar, 202).Value = $"%{query.Trim()}%";

        var results = new List<MemberDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapMember(reader));
        }

        return results;
    }

    public async Task<MemberDto?> GetMemberByIdAsync(int memberId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT MemberID, MemberName, Email, Phone, Balance, MembershipStatus, CreatedAt
            FROM dbo.Members
            WHERE MemberID = @MemberID;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = memberId;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapMember(reader) : null;
    }

    public async Task<IReadOnlyList<PaymentRecordDto>> GetMemberPaymentsAsync(
        int memberId, int limit = 20, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (@Limit)
                PaymentID, MemberID, Amount, PaymentMethod, PaymentStatus, ReferenceNumber, CreatedAt
            FROM dbo.Payments1
            WHERE MemberID = @MemberID
            ORDER BY CreatedAt DESC, PaymentID DESC;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@Limit", SqlDbType.Int).Value = Math.Clamp(limit, 1, 100);
        cmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = memberId;

        var results = new List<PaymentRecordDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new PaymentRecordDto(
                PaymentId: reader.GetInt32(0),
                MemberId: reader.GetInt32(1),
                Amount: reader.GetDecimal(2),
                PaymentMethod: reader.IsDBNull(3) ? null : reader.GetString(3),
                PaymentStatus: reader.GetString(4),
                ReferenceNumber: reader.IsDBNull(5) ? null : reader.GetString(5),
                CreatedAt: reader.GetDateTime(6)));
        }

        return results;
    }

    public async Task<IReadOnlyList<PosTransactionDto>> GetMemberTransactionsAsync(
        int memberId, int limit = 20, CancellationToken ct = default)
    {
        const string sql = """
            SELECT TOP (@Limit)
                TransactionID, MemberID, Amount, TransactionType, TransactionStatus, CreatedAt
            FROM dbo.Transactions
            WHERE MemberID = @MemberID
            ORDER BY CreatedAt DESC, TransactionID DESC;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@Limit", SqlDbType.Int).Value = Math.Clamp(limit, 1, 100);
        cmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = memberId;

        var results = new List<PosTransactionDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new PosTransactionDto(
                TransactionId: reader.GetInt32(0),
                MemberId: reader.GetInt32(1),
                Amount: reader.GetDecimal(2),
                TransactionType: reader.IsDBNull(3) ? null : reader.GetString(3),
                TransactionStatus: reader.GetString(4),
                CreatedAt: reader.GetDateTime(5)));
        }

        return results;
    }

    public async Task<IReadOnlyList<RoomDto>> GetRoomsAsync(bool activeOnly = true, CancellationToken ct = default)
    {
        const string sql = """
            SELECT RoomID, RoomName, IsActive
            FROM dbo.Rooms
            WHERE (@ActiveOnly = 0 OR IsActive = 1)
            ORDER BY RoomName ASC;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@ActiveOnly", SqlDbType.Bit).Value = activeOnly;

        var results = new List<RoomDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new RoomDto(
                RoomId: reader.GetInt32(0),
                RoomName: reader.GetString(1),
                IsActive: reader.GetBoolean(2)));
        }

        return results;
    }

    public async Task<IReadOnlyList<BookingDto>> GetBookingsByMemberAsync(
        int memberId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                b.BookingID, b.MemberID, m.MemberName, b.SlotID, r.RoomName,
                s.SlotDate, s.StartTime, s.EndTime, b.BookingStatus, b.CreatedAt
            FROM dbo.Bookings b
            JOIN dbo.Members m ON m.MemberID = b.MemberID
            JOIN dbo.RoomSlots s ON s.SlotID = b.SlotID
            JOIN dbo.Rooms r ON r.RoomID = s.RoomID
            WHERE b.MemberID = @MemberID
            ORDER BY s.SlotDate DESC, s.StartTime DESC;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = memberId;

        var results = new List<BookingDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(MapBooking(reader));
        }

        return results;
    }

    public async Task<BookingDto?> GetBookingByIdAsync(int bookingId, CancellationToken ct = default)
    {
        const string sql = """
            SELECT
                b.BookingID, b.MemberID, m.MemberName, b.SlotID, r.RoomName,
                s.SlotDate, s.StartTime, s.EndTime, b.BookingStatus, b.CreatedAt
            FROM dbo.Bookings b
            JOIN dbo.Members m ON m.MemberID = b.MemberID
            JOIN dbo.RoomSlots s ON s.SlotID = b.SlotID
            JOIN dbo.Rooms r ON r.RoomID = s.RoomID
            WHERE b.BookingID = @BookingID;
            """;

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand(sql, conn);
        cmd.Parameters.Add("@BookingID", SqlDbType.Int).Value = bookingId;

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct) ? MapBooking(reader) : null;
    }

    private static MemberDto MapMember(SqlDataReader reader) => new(
        MemberId: reader.GetInt32(0),
        MemberName: reader.GetString(1),
        Email: reader.IsDBNull(2) ? null : reader.GetString(2),
        Phone: reader.IsDBNull(3) ? null : reader.GetString(3),
        Balance: reader.GetDecimal(4),
        MembershipStatus: reader.GetString(5),
        CreatedAt: reader.GetDateTime(6));

    private static BookingDto MapBooking(SqlDataReader reader) => new(
        BookingId: reader.GetInt32(0),
        MemberId: reader.GetInt32(1),
        MemberName: reader.GetString(2),
        SlotId: reader.GetInt32(3),
        RoomName: reader.GetString(4),
        SlotDate: DateOnly.FromDateTime(reader.GetDateTime(5)),
        StartTime: TimeOnly.FromTimeSpan(reader.GetTimeSpan(6)),
        EndTime: TimeOnly.FromTimeSpan(reader.GetTimeSpan(7)),
        BookingStatus: reader.GetString(8),
        CreatedAt: reader.GetDateTime(9));
}