using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using PaymentsApp.ApiService.Domain;
using PaymentsApp.ApiService.Infrastructure.Persistence;

namespace PaymentsApp.ApiService.Features.Payments;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/accounts/{caseId:guid}/payments",
                async Task<Results<Ok<IReadOnlyList<PaymentResponse>>, NotFound>> (
                    Guid caseId,
                    PaymentsDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var accountId = await dbContext.Accounts
                        .AsNoTracking()
                        .Where(item => item.CaseId == caseId)
                        .Select(item => (Guid?)item.AccountId)
                        .SingleOrDefaultAsync(cancellationToken);

                    if (accountId is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var recordedPayments = await dbContext.Payments
                        .AsNoTracking()
                        .Where(item => item.AccountId == accountId)
                        .OrderByDescending(item => item.PaymentDate)
                        .ThenByDescending(item => item.RecordedAt)
                        .ToListAsync(cancellationToken);

                    return TypedResults.Ok<IReadOnlyList<PaymentResponse>>(
                        recordedPayments.Select(ToResponse).ToArray());
                })
            .WithName("GetAccountPayments")
            .WithSummary("Gets recorded payments for an account")
            .Produces<IReadOnlyList<PaymentResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .RequireAuthorization("Managers");

        endpoints.MapPost(
                "/api/accounts/{caseId:guid}/payments",
                async Task<Results<Created<PaymentResponse>, NotFound, BadRequest<string>, Conflict<string>>> (
                    Guid caseId,
                    RecordPaymentRequest request,
                    PaymentsDbContext dbContext,
                    TimeProvider timeProvider,
                    CancellationToken cancellationToken) =>
                {
                    var paymentDate = request.PaymentDate!.Value;
                    var totalAmount = request.TotalAmount!.Value;
                    var principalAllocation = request.PrincipalAllocation!.Value;
                    var interestAllocation = request.InterestAllocation!.Value;
                    var additionalCostsAllocation = request.AdditionalCostsAllocation!.Value;
                    var externalId = request.ExternalId.Trim();

                    if (string.IsNullOrWhiteSpace(externalId))
                    {
                        return TypedResults.BadRequest("External ID must not be empty.");
                    }

                    if (paymentDate == default || paymentDate > timeProvider.GetUtcNow())
                    {
                        return TypedResults.BadRequest(
                            "Payment date must be provided and cannot be in the future.");
                    }

                    if (!HasCurrencyPrecision(totalAmount)
                        || !HasCurrencyPrecision(principalAllocation)
                        || !HasCurrencyPrecision(interestAllocation)
                        || !HasCurrencyPrecision(additionalCostsAllocation))
                    {
                        return TypedResults.BadRequest(
                            "Payment amounts cannot have more than two decimal places.");
                    }

                    if (principalAllocation + interestAllocation + additionalCostsAllocation != totalAmount)
                    {
                        return TypedResults.BadRequest(
                            "Principal, interest, and additional-cost allocations must sum to the total amount.");
                    }

                    await using var transaction =
                        await dbContext.Database.BeginTransactionAsync(cancellationToken);

                    var account = await dbContext.Accounts.SingleOrDefaultAsync(
                        item => item.CaseId == caseId,
                        cancellationToken);

                    if (account is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var paymentAlreadyExists = await dbContext.Payments.AnyAsync(
                        item => item.AccountId == account.AccountId
                            && item.ExternalId == externalId,
                        cancellationToken);

                    if (paymentAlreadyExists)
                    {
                        return TypedResults.Conflict(
                            "A payment with this external ID already exists for the account.");
                    }

                    var previousPrincipalPaid = account.PrincipalPaid;
                    var previousInterestPaid = account.InterestPaid;
                    var previousAdditionalCostsPaid = account.AdditionalCostsPaid;

                    try
                    {
                        account.ApplyPayment(
                            totalAmount,
                            principalAllocation,
                            interestAllocation,
                            additionalCostsAllocation);
                    }
                    catch (ArgumentException exception)
                    {
                        return TypedResults.BadRequest(exception.Message);
                    }
                    catch (InvalidOperationException exception)
                    {
                        return TypedResults.BadRequest(exception.Message);
                    }

                    var nextPrincipalPaid = account.PrincipalPaid;
                    var nextInterestPaid = account.InterestPaid;
                    var nextAdditionalCostsPaid = account.AdditionalCostsPaid;
                    dbContext.Entry(account).State = EntityState.Detached;

                    var accountUpdated = await dbContext.Accounts
                        .Where(item => item.AccountId == account.AccountId
                            && item.PrincipalPaid == previousPrincipalPaid
                            && item.InterestPaid == previousInterestPaid
                            && item.AdditionalCostsPaid == previousAdditionalCostsPaid)
                        .ExecuteUpdateAsync(
                            setters => setters
                                .SetProperty(item => item.PrincipalPaid, nextPrincipalPaid)
                                .SetProperty(item => item.InterestPaid, nextInterestPaid)
                                .SetProperty(item => item.AdditionalCostsPaid, nextAdditionalCostsPaid),
                            cancellationToken);

                    if (accountUpdated == 0)
                    {
                        return TypedResults.Conflict(
                            "Account balances changed while recording the payment. Refresh and retry.");
                    }

                    var payment = ManualPayment.Create(
                        account.AccountId,
                        externalId,
                        paymentDate,
                        totalAmount,
                        principalAllocation,
                        interestAllocation,
                        additionalCostsAllocation,
                        timeProvider.GetUtcNow());

                    await dbContext.Payments.AddAsync(payment, cancellationToken);

                    try
                    {
                        await dbContext.SaveChangesAsync(cancellationToken);
                        await transaction.CommitAsync(cancellationToken);
                    }
                    catch (DbUpdateException exception) when (IsDuplicateExternalId(exception))
                    {
                        return TypedResults.Conflict(
                            "A payment with this external ID already exists for the account.");
                    }

                    return TypedResults.Created(
                        $"/api/accounts/{caseId}/payments/{payment.PaymentId}",
                        ToResponse(payment));
                })
            .WithName("RecordManualPayment")
            .WithSummary("Records a manually entered payment against an account")
            .WithDescription(
                "Requires an explicit allocation to principal, interest, and additional costs. " +
                "The allocations must sum to the total payment and cannot exceed each remaining balance.")
            .Produces<PaymentResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status409Conflict)
            .RequireAuthorization("Managers");

        endpoints.MapGet(
                "/api/accounts/{caseId:guid}/payments/{paymentId:guid}",
                async Task<Results<Ok<PaymentResponse>, NotFound>> (
                    Guid caseId,
                    Guid paymentId,
                    PaymentsDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var payment = await dbContext.Payments
                        .AsNoTracking()
                        .Where(item => item.PaymentId == paymentId)
                        .Join(
                            dbContext.Accounts,
                            item => item.AccountId,
                            account => account.AccountId,
                            (item, account) => new { Payment = item, account.CaseId })
                        .Where(item => item.CaseId == caseId)
                        .Select(item => item.Payment)
                        .SingleOrDefaultAsync(cancellationToken);

                    return payment is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(ToResponse(payment));
                })
            .WithName("GetManualPayment")
            .WithSummary("Gets a recorded payment")
            .Produces<PaymentResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .RequireAuthorization("Managers");
    }

    private static PaymentResponse ToResponse(ManualPayment payment) =>
        new(
            payment.PaymentId,
            payment.AccountId,
            payment.ExternalId,
            payment.PaymentDate,
            payment.TotalAmount,
            payment.PrincipalAllocation,
            payment.InterestAllocation,
            payment.AdditionalCostsAllocation,
            payment.RecordedAt);

    private static bool HasCurrencyPrecision(decimal amount) =>
        decimal.Round(amount, 2) == amount;

    private static bool IsDuplicateExternalId(DbUpdateException exception)
    {
        for (var innerException = exception.InnerException;
             innerException is not null;
             innerException = innerException.InnerException)
        {
            if (innerException is PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: "ix_manual_payments_account_id_external_id"
                })
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Explicit account-bucket allocation for a manually recorded payment.</summary>
public sealed record RecordPaymentRequest
{
    /// <summary>Unique external reference for this payment within the account.</summary>
    [Required, StringLength(128)]
    public required string ExternalId { get; init; }

    /// <summary>Date and time the payment was received.</summary>
    [Required]
    public DateTimeOffset? PaymentDate { get; init; }

    /// <summary>Total amount received.</summary>
    [Required, Range(typeof(decimal), "0.01", "9999999999999999.99")]
    public decimal? TotalAmount { get; init; }

    /// <summary>Amount allocated to principal; provide zero when none is allocated.</summary>
    [Required, Range(typeof(decimal), "0", "9999999999999999.99")]
    public decimal? PrincipalAllocation { get; init; }

    /// <summary>Amount allocated to interest; provide zero when none is allocated.</summary>
    [Required, Range(typeof(decimal), "0", "9999999999999999.99")]
    public decimal? InterestAllocation { get; init; }

    /// <summary>Amount allocated to additional costs; provide zero when none is allocated.</summary>
    [Required, Range(typeof(decimal), "0", "9999999999999999.99")]
    public decimal? AdditionalCostsAllocation { get; init; }
}

/// <summary>Recorded payment with its explicit allocation and account reference.</summary>
public sealed record PaymentResponse(
    Guid PaymentId,
    Guid AccountId,
    string ExternalId,
    DateTimeOffset PaymentDate,
    decimal TotalAmount,
    decimal PrincipalAllocation,
    decimal InterestAllocation,
    decimal AdditionalCostsAllocation,
    DateTimeOffset RecordedAt);
