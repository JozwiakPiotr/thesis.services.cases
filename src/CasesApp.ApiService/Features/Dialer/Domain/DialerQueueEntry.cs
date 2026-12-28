using CasesApp.ApiService.Domain;

namespace CasesApp.ApiService.Features.Dialer.Domain;

public sealed class DialerQueueEntry
{
    private DialerQueueEntry()
    {
    }

    private DialerQueueEntry(
        Guid id,
        string negotiatorId,
        DebtCase debtCase,
        DateTimeOffset addedAt)
    {
        Id = id;
        NegotiatorId = negotiatorId;
        DebtCaseId = debtCase.Id;
        DebtCase = debtCase;
        AddedAt = addedAt;
    }

    public Guid Id { get; private set; }
    public string NegotiatorId { get; private set; } = null!;
    public Guid DebtCaseId { get; private set; }
    public DebtCase DebtCase { get; private set; } = null!;
    public DateTimeOffset AddedAt { get; private set; }

    public static DialerQueueEntry Add(
        Guid id,
        string negotiatorId,
        DebtCase debtCase,
        DateTimeOffset addedAt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(negotiatorId);
        ArgumentNullException.ThrowIfNull(debtCase);

        if (debtCase.LifecycleStatus != DebtCaseLifecycleStatus.Active
            || debtCase.NegotiatorId != negotiatorId)
        {
            throw new InvalidOperationException(
                "Only an active case assigned to the negotiator can be queued.");
        }

        return new DialerQueueEntry(id, negotiatorId, debtCase, addedAt);
    }
}
