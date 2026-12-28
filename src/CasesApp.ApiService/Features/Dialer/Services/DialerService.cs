using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.Dialer.Domain;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CasesApp.ApiService.Features.Dialer.Services;

public sealed class DialerService(
    DebtCaseDbContext dbContext,
    TimeProvider timeProvider) : IDialerService
{
    public async Task<DialerCommandResult> SetAvailabilityAsync(
        string negotiatorId,
        NegotiatorAvailability availability,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(availability))
        {
            return InvalidAvailability();
        }

        var negotiator = await GetActiveNegotiatorAsync(negotiatorId, cancellationToken);
        if (negotiator is null)
        {
            return new DialerCommandResult(DialerCommandStatus.Forbidden);
        }

        if (await HasActiveCallAsync(negotiatorId, cancellationToken))
        {
            return Conflict("Availability cannot be changed while a call is active.");
        }

        negotiator.SetAvailability(availability);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The negotiator's availability changed. Refresh and try again.");
        }

        return new DialerCommandResult(DialerCommandStatus.Success);
    }

    public async Task<DialerCommandResult> StartCallAsync(
        string negotiatorId,
        string caseNumber,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(caseNumber) || caseNumber.Length > 200)
        {
            return InvalidRequest("A valid case number is required.");
        }

        var negotiator = await GetActiveNegotiatorAsync(negotiatorId, cancellationToken);
        if (negotiator is null)
        {
            return new DialerCommandResult(DialerCommandStatus.Forbidden);
        }

        if (negotiator.Availability != NegotiatorAvailability.Ready
            || await HasActiveCallAsync(negotiatorId, cancellationToken))
        {
            return Conflict("The negotiator must be ready and have no active call.");
        }

        var debtCase = await dbContext.DebtCases
            .SingleOrDefaultAsync(
                item => item.CaseNumber == caseNumber
                    && item.NegotiatorId == negotiatorId
                    && item.LifecycleStatus == DebtCaseLifecycleStatus.Active,
                cancellationToken);
        if (debtCase is null)
        {
            return new DialerCommandResult(DialerCommandStatus.NotFound);
        }

        var currentDate = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        DialerCall? pendingPromise = null;
        if (debtCase.OperationalStatus == DebtCaseOperationalStatus.PromiseToPayActive)
        {
            pendingPromise = await dbContext.DialerCalls
                .Where(item =>
                    item.DebtCaseId == debtCase.Id
                    && item.PaymentPromiseMade == true
                    && item.PaymentPromiseOutcome == PaymentPromiseOutcome.Pending)
                .OrderByDescending(item => item.EndedAt)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (!debtCase.IsDialerEligible(currentDate, pendingPromise?.PaymentPromiseDueDate))
        {
            return Conflict("A pending payment promise keeps this case unavailable until its due date is missed.");
        }

        if (pendingPromise is not null)
        {
            pendingPromise.MarkPromiseBroken(currentDate);
            debtCase.MarkPaymentPromiseBroken();
        }

        var startedAt = timeProvider.GetUtcNow();
        negotiator.StartCall();
        var call = DialerCall.Start(Guid.NewGuid(), negotiatorId, debtCase, startedAt);
        await dbContext.DialerCalls.AddAsync(call, cancellationToken);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The negotiator's availability changed. Refresh and try again.");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException() is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation
            })
        {
            return Conflict("The negotiator already has an active call.");
        }

        return new DialerCommandResult(DialerCommandStatus.Success, call.Id);
    }

    public async Task<DialerCommandResult> EndCallAsync(
        string negotiatorId,
        Guid callId,
        bool contactMade,
        bool paymentPromiseMade,
        DateOnly? paymentPromiseDueDate,
        PaymentPromiseOutcome? paymentPromiseOutcome,
        string? notes,
        CancellationToken cancellationToken)
    {
        var negotiator = await dbContext.Negotiators
            .SingleOrDefaultAsync(
                item => item.KeycloakUserId == negotiatorId,
                cancellationToken);
        if (negotiator is null || !negotiator.IsActive)
        {
            return new DialerCommandResult(DialerCommandStatus.Forbidden);
        }

        var call = await dbContext.DialerCalls
            .Include(item => item.DebtCase)
            .SingleOrDefaultAsync(
                item => item.Id == callId && item.NegotiatorId == negotiatorId,
                cancellationToken);
        if (call is null)
        {
            return new DialerCommandResult(DialerCommandStatus.NotFound);
        }

        try
        {
            call.End(
                timeProvider.GetUtcNow(),
                contactMade,
                paymentPromiseMade,
                paymentPromiseDueDate,
                paymentPromiseOutcome,
                notes);
        }
        catch (ArgumentException exception)
        {
            return InvalidRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }

        if (call.DebtCase.LifecycleStatus == DebtCaseLifecycleStatus.Active)
        {
            call.DebtCase.RecordCallOutcome(
                contactMade,
                paymentPromiseMade,
                paymentPromiseOutcome);
        }

        negotiator.EndCall();
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict("The call state changed. Refresh and try again.");
        }

        return new DialerCommandResult(DialerCommandStatus.Success);
    }

    private Task<Negotiator?> GetActiveNegotiatorAsync(
        string negotiatorId,
        CancellationToken cancellationToken) =>
        dbContext.Negotiators.SingleOrDefaultAsync(
            item => item.KeycloakUserId == negotiatorId && item.IsActive,
            cancellationToken);

    private Task<bool> HasActiveCallAsync(
        string negotiatorId,
        CancellationToken cancellationToken) =>
        dbContext.DialerCalls.AnyAsync(
            item => item.NegotiatorId == negotiatorId && item.EndedAt == null,
            cancellationToken);

    private static DialerCommandResult InvalidAvailability() =>
        InvalidRequest("Availability must be Ready or Unavailable.");

    private static DialerCommandResult InvalidRequest(string message) =>
        new(DialerCommandStatus.InvalidRequest, Message: message);

    private static DialerCommandResult Conflict(string message) =>
        new(DialerCommandStatus.Conflict, Message: message);
}
