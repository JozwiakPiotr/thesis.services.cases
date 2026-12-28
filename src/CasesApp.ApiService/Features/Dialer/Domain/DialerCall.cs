using CasesApp.ApiService.Domain;

namespace CasesApp.ApiService.Features.Dialer.Domain;

public sealed class DialerCall
{
    private DialerCall()
    {
    }

    private DialerCall(
        Guid id,
        string negotiatorId,
        DebtCase debtCase,
        DateTimeOffset startedAt)
    {
        Id = id;
        NegotiatorId = negotiatorId;
        DebtCaseId = debtCase.Id;
        DebtCase = debtCase;
        StartedAt = startedAt;
    }

    public Guid Id { get; private set; }
    public string NegotiatorId { get; private set; } = null!;
    public Guid DebtCaseId { get; private set; }
    public DebtCase DebtCase { get; private set; } = null!;
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? EndedAt { get; private set; }
    public bool? ContactMade { get; private set; }
    public bool? PaymentPromiseMade { get; private set; }
    public DateOnly? PaymentPromiseDueDate { get; private set; }
    public PaymentPromiseOutcome? PaymentPromiseOutcome { get; private set; }
    public string? Notes { get; private set; }

    public static DialerCall Start(
        Guid id,
        string negotiatorId,
        DebtCase debtCase,
        DateTimeOffset startedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(negotiatorId);
        ArgumentNullException.ThrowIfNull(debtCase);

        return new DialerCall(id, negotiatorId, debtCase, startedAt);
    }

    public void End(
        DateTimeOffset endedAt,
        bool contactMade,
        bool paymentPromiseMade,
        DateOnly? paymentPromiseDueDate,
        PaymentPromiseOutcome? paymentPromiseOutcome,
        string? notes)
    {
        if (EndedAt is not null)
        {
            throw new InvalidOperationException("The call has already ended.");
        }

        if (endedAt <= StartedAt)
        {
            throw new ArgumentOutOfRangeException(nameof(endedAt), "The end time must be after the start time.");
        }

        if (paymentPromiseMade)
        {
            if (!contactMade)
            {
                throw new ArgumentException("A payment promise requires contact with the debtor.");
            }

            if (paymentPromiseDueDate is null || paymentPromiseOutcome is null)
            {
                throw new ArgumentException(
                    "A payment promise requires a due date and an outcome.");
            }

            if (!Enum.IsDefined(paymentPromiseOutcome.Value))
            {
                throw new ArgumentOutOfRangeException(nameof(paymentPromiseOutcome));
            }

            if (paymentPromiseDueDate < DateOnly.FromDateTime(StartedAt.UtcDateTime))
            {
                throw new ArgumentException("The payment promise due date cannot be before the call.");
            }

            if (paymentPromiseOutcome == global::CasesApp.ApiService.Domain.PaymentPromiseOutcome.Broken
                && paymentPromiseDueDate >= DateOnly.FromDateTime(endedAt.UtcDateTime))
            {
                throw new ArgumentException(
                    "A promise cannot be marked broken before its due date is missed.");
            }
        }
        else if (paymentPromiseDueDate is not null || paymentPromiseOutcome is not null)
        {
            throw new ArgumentException(
                "A due date and outcome can only be recorded when a payment promise was made.");
        }

        if (notes?.Length > 4000)
        {
            throw new ArgumentException("Call notes cannot exceed 4000 characters.", nameof(notes));
        }

        EndedAt = endedAt;
        ContactMade = contactMade;
        PaymentPromiseMade = paymentPromiseMade;
        PaymentPromiseDueDate = paymentPromiseDueDate;
        PaymentPromiseOutcome = paymentPromiseOutcome;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
    }

    public void MarkPromiseBroken(DateOnly currentDate)
    {
        if (EndedAt is null
            || PaymentPromiseMade != true
            || PaymentPromiseOutcome != global::CasesApp.ApiService.Domain.PaymentPromiseOutcome.Pending
            || PaymentPromiseDueDate is null
            || PaymentPromiseDueDate >= currentDate)
        {
            throw new InvalidOperationException("Only a missed pending promise can be marked broken.");
        }

        PaymentPromiseOutcome = global::CasesApp.ApiService.Domain.PaymentPromiseOutcome.Broken;
    }
}
