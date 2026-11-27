using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using CobaltJarvis.Shared.Contracts;

namespace CobaltJarvis.Api.Services;

public sealed record PendingConfirmation(
    string Token,
    string StaffUserId,
    string ActionType,
    string PayloadJson,
    DateTimeOffset ExpiresAtUtc);

public interface IConfirmationTokenService
{
    ConfirmationChallengeDto CreateChallenge<TPayload>(
        string staffUserId,
        string actionType,
        TPayload payload,
        string summaryForStaff,
        IReadOnlyDictionary<string, string> details,
        TimeSpan? ttl = null);

    bool TryConsume<TPayload>(
        string token,
        string staffUserId,
        string expectedActionType,
        out TPayload? payload,
        out string? failureReason);
}

public sealed class InMemoryConfirmationTokenService : IConfirmationTokenService
{
    private readonly ConcurrentDictionary<string, PendingConfirmation> _store = new();
    private static readonly TimeSpan DefaultTtl = TimeSpan.FromMinutes(5);

    public ConfirmationChallengeDto CreateChallenge<TPayload>(
        string staffUserId,
        string actionType,
        TPayload payload,
        string summaryForStaff,
        IReadOnlyDictionary<string, string> details,
        TimeSpan? ttl = null)
    {
        PurgeExpired();

        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var expiresAt = DateTimeOffset.UtcNow.Add(ttl ?? DefaultTtl);
        var pending = new PendingConfirmation(
            token,
            staffUserId,
            actionType,
            JsonSerializer.Serialize(payload),
            expiresAt);

        _store[token] = pending;

        return new ConfirmationChallengeDto(
            token,
            actionType,
            summaryForStaff,
            expiresAt,
            details);
    }

    public bool TryConsume<TPayload>(
        string token,
        string staffUserId,
        string expectedActionType,
        out TPayload? payload,
        out string? failureReason)
    {
        payload = default;

        if (!_store.TryRemove(token, out var pending))
        {
            failureReason = "Confirmation token was not found or has already been used.";
            return false;
        }

        if (pending.ExpiresAtUtc < DateTimeOffset.UtcNow)
        {
            failureReason = "Confirmation token has expired. Please prepare the action again.";
            return false;
        }

        if (!string.Equals(pending.StaffUserId, staffUserId, StringComparison.Ordinal))
        {
            failureReason = "Confirmation token does not belong to the requesting staff member.";
            return false;
        }

        if (!string.Equals(pending.ActionType, expectedActionType, StringComparison.Ordinal))
        {
            failureReason = "Confirmation token does not match the requested operation.";
            return false;
        }

        payload = JsonSerializer.Deserialize<TPayload>(pending.PayloadJson);
        failureReason = payload is null ? "Corrupted confirmation payload." : null;
        return payload is not null;
    }

    private void PurgeExpired()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var kvp in _store)
        {
            if (kvp.Value.ExpiresAtUtc < now)
            {
                _store.TryRemove(kvp.Key, out _);
            }
        }
    }
}