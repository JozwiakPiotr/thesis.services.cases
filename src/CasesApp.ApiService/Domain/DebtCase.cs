namespace CasesApp.ApiService.Domain;

public sealed class DebtCase
{
    private DebtCase()
    {
    }

    private DebtCase(
        Guid id,
        string caseNumber,
        Guid creditorId,
        string externalReferenceNumber,
        string documentNumber,
        DateOnly issueDate,
        DateOnly dueDate,
        Debtor debtor)
    {
        Id = id;
        CaseNumber = caseNumber;
        CreditorId = creditorId;
        ExternalReferenceNumber = externalReferenceNumber;
        DocumentNumber = documentNumber;
        IssueDate = issueDate;
        DueDate = dueDate;
        Debtor = debtor;
        LifecycleStatus = DebtCaseLifecycleStatus.Draft;
        OperationalStatus = DebtCaseOperationalStatus.New;
        CreatedAt = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string CaseNumber { get; private set; } = null!;
    public Guid CreditorId { get; private set; }
    public string ExternalReferenceNumber { get; private set; } = null!;
    public string DocumentNumber { get; private set; } = null!;
    public DateOnly IssueDate { get; private set; }
    public DateOnly DueDate { get; private set; }
    public DebtCaseLifecycleStatus LifecycleStatus { get; private set; }
    public DebtCaseOperationalStatus OperationalStatus { get; private set; }
    public DateTimeOffset? ActivatedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public DebtCaseClosureReason? ClosureReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public string? NegotiatorId { get; private set; }
    public Debtor Debtor { get; private set; } = null!;

    public static DebtCase Create(
        Guid id,
        Guid creditorId,
        string externalReferenceNumber,
        string documentNumber,
        DateOnly issueDate,
        DateOnly dueDate,
        Debtor debtor) =>
        new(
            id,
            $"CASE-{id:N}",
            creditorId,
            externalReferenceNumber,
            documentNumber,
            issueDate,
            dueDate,
            debtor);

    public void Activate(DateTimeOffset activatedAt)
    {
        if (LifecycleStatus != DebtCaseLifecycleStatus.Draft)
        {
            throw new InvalidOperationException(
                $"A case in status '{LifecycleStatus}' cannot be activated.");
        }

        LifecycleStatus = DebtCaseLifecycleStatus.Active;
        ActivatedAt = activatedAt;
    }

    public bool Close(DebtCaseClosureReason reason, DateTimeOffset closedAt)
    {
        if (LifecycleStatus == DebtCaseLifecycleStatus.Closed)
        {
            return false;
        }

        if (LifecycleStatus != DebtCaseLifecycleStatus.Active)
        {
            throw new InvalidOperationException(
                $"A case in status '{LifecycleStatus}' cannot be closed automatically.");
        }

        if (!Enum.IsDefined(reason))
        {
            throw new ArgumentOutOfRangeException(nameof(reason));
        }

        LifecycleStatus = DebtCaseLifecycleStatus.Closed;
        ClosedAt = closedAt;
        ClosureReason = reason;
        return true;
    }

    public void AssignNegotiator(string negotiatorId)
    {
        if (string.IsNullOrWhiteSpace(negotiatorId))
        {
            throw new ArgumentException("A negotiator ID is required.", nameof(negotiatorId));
        }

        NegotiatorId = negotiatorId;
    }

    public void RecordCallOutcome(
        bool contactMade,
        bool paymentPromiseMade,
        PaymentPromiseOutcome? paymentPromiseOutcome)
    {
        if (LifecycleStatus != DebtCaseLifecycleStatus.Active)
        {
            throw new InvalidOperationException("Only an active case can have a call outcome recorded.");
        }

        if (paymentPromiseMade)
        {
            if (!contactMade)
            {
                throw new ArgumentException("A payment promise requires contact with the debtor.");
            }

            if (paymentPromiseOutcome is null)
            {
                throw new ArgumentException("A payment promise outcome is required.");
            }

            OperationalStatus = paymentPromiseOutcome.Value switch
            {
                PaymentPromiseOutcome.Pending => DebtCaseOperationalStatus.PromiseToPayActive,
                PaymentPromiseOutcome.Broken => DebtCaseOperationalStatus.PromiseToPayBroken,
                PaymentPromiseOutcome.Fulfilled => DebtCaseOperationalStatus.InContact,
                _ => throw new ArgumentOutOfRangeException(nameof(paymentPromiseOutcome))
            };
            return;
        }

        if (paymentPromiseOutcome is not null)
        {
            throw new ArgumentException(
                "A payment promise outcome cannot be recorded when no promise was made.");
        }

        OperationalStatus = contactMade
            ? DebtCaseOperationalStatus.InContact
            : DebtCaseOperationalStatus.NoContact;
    }

    public bool IsDialerEligible(DateOnly currentDate, DateOnly? activePromiseDueDate) =>
        LifecycleStatus == DebtCaseLifecycleStatus.Active
        && (OperationalStatus != DebtCaseOperationalStatus.PromiseToPayActive
            || activePromiseDueDate is not null && activePromiseDueDate < currentDate);

    public void MarkPaymentPromiseBroken()
    {
        if (OperationalStatus != DebtCaseOperationalStatus.PromiseToPayActive)
        {
            throw new InvalidOperationException("The case has no active payment promise.");
        }

        OperationalStatus = DebtCaseOperationalStatus.PromiseToPayBroken;
    }
}
