using CobaltJarvis.Api.Data;
using CobaltJarvis.Api.Security;
using CobaltJarvis.Api.Services;
using CobaltJarvis.Shared.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace CobaltJarvis.Api.Controllers;

[ApiController]
[Route("api")]
public sealed class PaymentsAndPosController(
    ICobaltReadRepository readRepo,
    ICobaltCommandRepository commandRepo,
    ICobaltBusinessRulesService rules,
    IConfirmationTokenService confirmations,
    StaffRequestContext staffContext,
    ILogger<PaymentsAndPosController> logger) : ControllerBase
{
    private const string ActionRecordPayment = "RECORD_PAYMENT";
    private const string ActionPosCharge = "POS_CHARGE";

    [HttpGet("payments/member/{memberId:int}")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<PaymentRecordDto>>>> GetPayments(
        int memberId, [FromQuery] int limit = 20, CancellationToken ct = default)
    {
        var items = await readRepo.GetMemberPaymentsAsync(memberId, limit, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<PaymentRecordDto>>(true, items));
    }

    [HttpPost("payments/prepare")]
    public async Task<ActionResult<ApiEnvelope<ConfirmationChallengeDto>>> PreparePayment(
        [FromBody] PreparePaymentRequest request, CancellationToken ct = default)
    {
        var member = await readRepo.GetMemberByIdAsync(request.MemberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<ConfirmationChallengeDto>(false, null, "MEMBER_NOT_FOUND", $"Member {request.MemberId} was not found."));
        }

        var check = rules.ValidatePaymentAmount(member, request.Amount);
        if (!check.Allowed)
        {
            return UnprocessableEntity(new ApiEnvelope<ConfirmationChallengeDto>(false, null, check.ErrorCode, check.Reason));
        }

        var summary = $"Record payment of {request.Amount:C} via {request.PaymentMethod} for {member.MemberName} (current balance: {member.Balance:C}).";
        var challenge = confirmations.CreateChallenge(
            staffContext.StaffUserId,
            ActionRecordPayment,
            request,
            summary,
            new Dictionary<string, string>
            {
                ["Member"] = $"{member.MemberName} (ID {member.MemberId})",
                ["Amount"] = request.Amount.ToString("C"),
                ["PaymentMethod"] = request.PaymentMethod,
                ["CurrentBalance"] = member.Balance.ToString("C")
            });

        return Ok(new ApiEnvelope<ConfirmationChallengeDto>(true, challenge));
    }

    [HttpPost("payments/commit")]
    public async Task<ActionResult<ApiEnvelope<PaymentRecordDto>>> CommitPayment(
        [FromBody] CommitConfirmationRequest request, CancellationToken ct = default)
    {
        if (!confirmations.TryConsume<PreparePaymentRequest>(
                request.ConfirmationToken, staffContext.StaffUserId, ActionRecordPayment, out var payload, out var reason) ||
            payload is null)
        {
            return BadRequest(new ApiEnvelope<PaymentRecordDto>(false, null, "INVALID_CONFIRMATION", reason));
        }

        var payment = await commandRepo.RecordPaymentAsync(payload, ct);
        logger.LogInformation("Staff {StaffUser} recorded Payment {PaymentId} for Member {MemberId} ({Amount})",
            staffContext.StaffUserId, payment.PaymentId, payment.MemberId, payment.Amount);

        return Ok(new ApiEnvelope<PaymentRecordDto>(true, payment));
    }

    [HttpGet("pos/member/{memberId:int}")]
    public async Task<ActionResult<ApiEnvelope<IReadOnlyList<PosTransactionDto>>>> GetPosTransactions(
        int memberId, [FromQuery] int limit = 20, CancellationToken ct = default)
    {
        var items = await readRepo.GetMemberTransactionsAsync(memberId, limit, ct);
        return Ok(new ApiEnvelope<IReadOnlyList<PosTransactionDto>>(true, items));
    }

    [HttpPost("pos/charges/prepare")]
    public async Task<ActionResult<ApiEnvelope<ConfirmationChallengeDto>>> PreparePosCharge(
        [FromBody] PreparePosChargeRequest request, CancellationToken ct = default)
    {
        var member = await readRepo.GetMemberByIdAsync(request.MemberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<ConfirmationChallengeDto>(false, null, "MEMBER_NOT_FOUND", $"Member {request.MemberId} was not found."));
        }

        var check = rules.ValidateMemberCanReceivePosCharge(member, request.Amount);
        if (!check.Allowed)
        {
            return UnprocessableEntity(new ApiEnvelope<ConfirmationChallengeDto>(false, null, check.ErrorCode, check.Reason));
        }

        var summary = $"Charge {request.Amount:C} ({request.TransactionType}) to {member.MemberName}'s account.";
        var challenge = confirmations.CreateChallenge(
            staffContext.StaffUserId,
            ActionPosCharge,
            request,
            summary,
            new Dictionary<string, string>
            {
                ["Member"] = $"{member.MemberName} (ID {member.MemberId})",
                ["Amount"] = request.Amount.ToString("C"),
                ["TransactionType"] = request.TransactionType
            });

        return Ok(new ApiEnvelope<ConfirmationChallengeDto>(true, challenge));
    }

    [HttpPost("pos/charges/commit")]
    public async Task<ActionResult<ApiEnvelope<PosTransactionDto>>> CommitPosCharge(
        [FromBody] CommitConfirmationRequest request, CancellationToken ct = default)
    {
        if (!confirmations.TryConsume<PreparePosChargeRequest>(
                request.ConfirmationToken, staffContext.StaffUserId, ActionPosCharge, out var payload, out var reason) ||
            payload is null)
        {
            return BadRequest(new ApiEnvelope<PosTransactionDto>(false, null, "INVALID_CONFIRMATION", reason));
        }

        var member = await readRepo.GetMemberByIdAsync(payload.MemberId, ct);
        if (member is null)
        {
            return NotFound(new ApiEnvelope<PosTransactionDto>(false, null, "MEMBER_NOT_FOUND", "Member no longer exists."));
        }

        var check = rules.ValidateMemberCanReceivePosCharge(member, payload.Amount);
        if (!check.Allowed)
        {
            return UnprocessableEntity(new ApiEnvelope<PosTransactionDto>(false, null, check.ErrorCode, check.Reason));
        }

        var txn = await commandRepo.RecordPosChargeAsync(payload, ct);
        logger.LogInformation("Staff {StaffUser} committed POS Charge {TransactionId} for Member {MemberId} ({Amount})",
            staffContext.StaffUserId, txn.TransactionId, txn.MemberId, txn.Amount);

        return Ok(new ApiEnvelope<PosTransactionDto>(true, txn));
    }
}