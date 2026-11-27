using CobaltJarvis.Shared.Contracts;

namespace CobaltJarvis.Api.Services;

public sealed record RuleCheckResult(bool Allowed, string? ErrorCode = null, string? Reason = null);

public interface ICobaltBusinessRulesService
{
    RuleCheckResult ValidateMemberCanBookRoom(MemberDto member);
    RuleCheckResult ValidateMemberCanReceivePosCharge(MemberDto member, decimal amount);
    RuleCheckResult ValidatePaymentAmount(MemberDto member, decimal amount);
}

public sealed class CobaltBusinessRulesService : ICobaltBusinessRulesService
{
    public RuleCheckResult ValidateMemberCanBookRoom(MemberDto member)
    {
        if (!string.Equals(member.MembershipStatus, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return new RuleCheckResult(
                false,
                "MEMBER_NOT_ACTIVE",
                $"Member '{member.MemberName}' has status '{member.MembershipStatus}'. Only Active members may book rooms.");
        }

        // Assumes Balance > 0 represents outstanding dues (verified against Delinquent rows).
        if (member.Balance > 0m)
        {
            return new RuleCheckResult(
                false,
                "OUTSTANDING_DUES",
                $"Member '{member.MemberName}' has an outstanding balance of {member.Balance:C}. Dues must be cleared before booking a room.");
        }

        return new RuleCheckResult(true);
    }

    public RuleCheckResult ValidateMemberCanReceivePosCharge(MemberDto member, decimal amount)
    {
        if (amount <= 0m)
        {
            return new RuleCheckResult(false, "INVALID_AMOUNT", "POS charge amount must be greater than zero.");
        }

        if (!string.Equals(member.MembershipStatus, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return new RuleCheckResult(
                false,
                "MEMBER_NOT_ACTIVE",
                $"Member '{member.MemberName}' has status '{member.MembershipStatus}'. Only Active members may receive POS charges.");
        }

        return new RuleCheckResult(true);
    }

    public RuleCheckResult ValidatePaymentAmount(MemberDto member, decimal amount)
    {
        if (amount <= 0m)
        {
            return new RuleCheckResult(false, "INVALID_AMOUNT", "Payment amount must be greater than zero.");
        }

        return new RuleCheckResult(true);
    }
}