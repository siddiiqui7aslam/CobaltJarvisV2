using System.Data;
using CobaltJarvis.Shared.Contracts;
using Microsoft.Data.SqlClient;

namespace CobaltJarvis.Api.Data;

public sealed record StoredProcExecutionResult(
    bool Succeeded,
    IReadOnlyList<Dictionary<string, object?>> Rows,
    string? Message = null);

public interface ICobaltCommandRepository
{
    Task<IReadOnlyList<Dictionary<string, object?>>> CheckRoomAvailabilityAsync(
        DateOnly slotDate, TimeOnly startTime, TimeOnly endTime, CancellationToken ct = default);

    Task<StoredProcExecutionResult> BookRoomAsync(
        PrepareBookRoomRequest request, CancellationToken ct = default);

    Task<StoredProcExecutionResult> CancelBookingAsync(
        int bookingId, CancellationToken ct = default);

    Task<PaymentRecordDto> RecordPaymentAsync(
        PreparePaymentRequest request, CancellationToken ct = default);

    Task<PosTransactionDto> RecordPosChargeAsync(
        PreparePosChargeRequest request, CancellationToken ct = default);
}

public sealed class CobaltCommandRepository(ISqlConnectionFactory connectionFactory) : ICobaltCommandRepository
{
    public async Task<IReadOnlyList<Dictionary<string, object?>>> CheckRoomAvailabilityAsync(
        DateOnly slotDate, TimeOnly startTime, TimeOnly endTime, CancellationToken ct = default)
    {
        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand("dbo.USP_CheckRoomAvailability", conn)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add("@SlotDate", SqlDbType.Date).Value = slotDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@StartTime", SqlDbType.Time).Value = startTime.ToTimeSpan();
        cmd.Parameters.Add("@EndTime", SqlDbType.Time).Value = endTime.ToTimeSpan();

        return await ReadRowsAsync(cmd, ct);
    }

    public async Task<StoredProcExecutionResult> BookRoomAsync(
        PrepareBookRoomRequest request, CancellationToken ct = default)
    {
        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand("dbo.USP_BookRoom", conn)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = request.MemberId;
        cmd.Parameters.Add("@RoomName", SqlDbType.NVarChar, 150).Value = request.RoomName.Trim();
        cmd.Parameters.Add("@SlotDate", SqlDbType.Date).Value = request.SlotDate.ToDateTime(TimeOnly.MinValue);
        cmd.Parameters.Add("@StartTime", SqlDbType.Time).Value = request.StartTime.ToTimeSpan();
        cmd.Parameters.Add("@EndTime", SqlDbType.Time).Value = request.EndTime.ToTimeSpan();

        try
        {
            var rows = await ReadRowsAsync(cmd, ct);
            return new StoredProcExecutionResult(true, rows, "Room booking executed via USP_BookRoom.");
        }
        catch (SqlException ex)
        {
            return new StoredProcExecutionResult(false, [], ex.Message);
        }
    }

    public async Task<StoredProcExecutionResult> CancelBookingAsync(
        int bookingId, CancellationToken ct = default)
    {
        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var cmd = new SqlCommand("dbo.USP_CancelBooking", conn)
        {
            CommandType = CommandType.StoredProcedure
        };

        cmd.Parameters.Add("@BookingID", SqlDbType.Int).Value = bookingId;

        try
        {
            var rows = await ReadRowsAsync(cmd, ct);
            return new StoredProcExecutionResult(true, rows, "Booking cancellation executed via USP_CancelBooking.");
        }
        catch (SqlException ex)
        {
            return new StoredProcExecutionResult(false, [], ex.Message);
        }
    }

    public async Task<PaymentRecordDto> RecordPaymentAsync(
        PreparePaymentRequest request, CancellationToken ct = default)
    {
        var reference = $"PAY-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(1000, 9999)}";

        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            const string insertSql = """
                INSERT INTO dbo.Payments1 (MemberID, Amount, PaymentMethod, PaymentStatus, ReferenceNumber, CreatedAt)
                OUTPUT INSERTED.PaymentID, INSERTED.MemberID, INSERTED.Amount, INSERTED.PaymentMethod,
                       INSERTED.PaymentStatus, INSERTED.ReferenceNumber, INSERTED.CreatedAt
                VALUES (@MemberID, @Amount, @PaymentMethod, 'Completed', @ReferenceNumber, SYSUTCDATETIME());
                """;

            PaymentRecordDto payment;
            await using (var insertCmd = new SqlCommand(insertSql, conn, tx))
            {
                insertCmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = request.MemberId;
                insertCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = request.Amount;
                insertCmd.Parameters.Add("@PaymentMethod", SqlDbType.NVarChar, 50).Value = request.PaymentMethod.Trim();
                insertCmd.Parameters.Add("@ReferenceNumber", SqlDbType.NVarChar, 100).Value = reference;

                await using var reader = await insertCmd.ExecuteReaderAsync(ct);
                await reader.ReadAsync(ct);
                payment = new PaymentRecordDto(
                    reader.GetInt32(0),
                    reader.GetInt32(1),
                    reader.GetDecimal(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.GetDateTime(6));
            }

            const string balanceSql = """
                UPDATE dbo.Members
                SET Balance = CASE WHEN Balance - @Amount < 0 THEN 0 ELSE Balance - @Amount END
                WHERE MemberID = @MemberID;
                """;

            await using (var balCmd = new SqlCommand(balanceSql, conn, tx))
            {
                balCmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = request.MemberId;
                balCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = request.Amount;
                await balCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return payment;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<PosTransactionDto> RecordPosChargeAsync(
        PreparePosChargeRequest request, CancellationToken ct = default)
    {
        await using var conn = await connectionFactory.CreateOpenConnectionAsync(ct);
        await using var tx = (SqlTransaction)await conn.BeginTransactionAsync(ct);

        try
        {
            const string insertSql = """
                INSERT INTO dbo.Transactions (MemberID, Amount, TransactionType, TransactionStatus, CreatedAt)
                OUTPUT INSERTED.TransactionID, INSERTED.MemberID, INSERTED.Amount,
                       INSERTED.TransactionType, INSERTED.TransactionStatus, INSERTED.CreatedAt
                VALUES (@MemberID, @Amount, @TransactionType, 'Completed', SYSUTCDATETIME());
                """;

            PosTransactionDto txn;
            await using (var insertCmd = new SqlCommand(insertSql, conn, tx))
            {
                insertCmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = request.MemberId;
                insertCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = request.Amount;
                insertCmd.Parameters.Add("@TransactionType", SqlDbType.NVarChar, 50).Value = request.TransactionType.Trim();

                await using var reader = await insertCmd.ExecuteReaderAsync(ct);
                await reader.ReadAsync(ct);
                txn = new PosTransactionDto(
                    reader.GetInt32(0),
                    reader.GetInt32(1),
                    reader.GetDecimal(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetString(4),
                    reader.GetDateTime(5));
            }

            const string balanceSql = """
                UPDATE dbo.Members
                SET Balance = Balance + @Amount
                WHERE MemberID = @MemberID;
                """;

            await using (var balCmd = new SqlCommand(balanceSql, conn, tx))
            {
                balCmd.Parameters.Add("@MemberID", SqlDbType.Int).Value = request.MemberId;
                balCmd.Parameters.Add("@Amount", SqlDbType.Decimal).Value = request.Amount;
                await balCmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            return txn;
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    private static async Task<IReadOnlyList<Dictionary<string, object?>>> ReadRowsAsync(
        SqlCommand cmd, CancellationToken ct)
    {
        var rows = new List<Dictionary<string, object?>>();
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++)
            {
                row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(row);
        }
        return rows;
    }
}