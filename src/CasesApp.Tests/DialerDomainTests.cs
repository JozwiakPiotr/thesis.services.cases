using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.Dialer.Domain;

namespace CasesApp.Tests;

public class DialerDomainTests
{
    [Test]
    public void NegotiatorAvailabilityFollowsCallLifecycle()
    {
        var negotiator = CreateNegotiator();

        Assert.That(negotiator.Availability, Is.EqualTo(NegotiatorAvailability.Unavailable));

        negotiator.SetAvailability(NegotiatorAvailability.Ready);
        negotiator.StartCall();

        Assert.That(negotiator.Availability, Is.EqualTo(NegotiatorAvailability.Unavailable));

        negotiator.EndCall();

        Assert.That(negotiator.Availability, Is.EqualTo(NegotiatorAvailability.Ready));
    }

    [Test]
    public void EndingCallRequiresConsistentPromiseDetails()
    {
        var call = CreateCall();
        var endedAt = call.StartedAt.AddMinutes(2);
        var dueDate = DateOnly.FromDateTime(call.StartedAt.UtcDateTime).AddDays(1);

        Assert.Throws<ArgumentException>(() =>
            call.End(endedAt, true, true, null, PaymentPromiseOutcome.Pending, null));
        Assert.Throws<ArgumentException>(() =>
            call.End(endedAt, false, false, dueDate, PaymentPromiseOutcome.Pending, null));
        Assert.Throws<ArgumentException>(() =>
            call.End(endedAt, false, true, dueDate, PaymentPromiseOutcome.Pending, null));

        call.End(endedAt, true, true, dueDate, PaymentPromiseOutcome.Pending, "Agreed to pay");

        Assert.That(call.EndedAt, Is.EqualTo(endedAt));
        Assert.That(call.PaymentPromiseMade, Is.True);
        Assert.That(call.PaymentPromiseDueDate, Is.EqualTo(dueDate));
        Assert.That(call.PaymentPromiseOutcome, Is.EqualTo(PaymentPromiseOutcome.Pending));
        Assert.That(call.Notes, Is.EqualTo("Agreed to pay"));
        Assert.Throws<InvalidOperationException>(() =>
            call.End(endedAt.AddMinutes(1), true, false, null, null, null));

        Assert.Throws<InvalidOperationException>(() => call.MarkPromiseBroken(dueDate));
        call.MarkPromiseBroken(dueDate.AddDays(1));
        Assert.That(call.PaymentPromiseOutcome, Is.EqualTo(PaymentPromiseOutcome.Broken));
    }

    [Test]
    public void CaseOperationalStatusTracksCallAndPromiseOutcome()
    {
        var debtCase = CreateActiveCase();

        debtCase.RecordCallOutcome(false, false, null);
        Assert.That(debtCase.OperationalStatus, Is.EqualTo(DebtCaseOperationalStatus.NoContact));

        debtCase.RecordCallOutcome(true, false, null);
        Assert.That(debtCase.OperationalStatus, Is.EqualTo(DebtCaseOperationalStatus.InContact));

        debtCase.RecordCallOutcome(true, true, PaymentPromiseOutcome.Pending);
        Assert.That(
            debtCase.OperationalStatus,
            Is.EqualTo(DebtCaseOperationalStatus.PromiseToPayActive));

        debtCase.RecordCallOutcome(true, true, PaymentPromiseOutcome.Broken);
        Assert.That(
            debtCase.OperationalStatus,
            Is.EqualTo(DebtCaseOperationalStatus.PromiseToPayBroken));
    }

    [Test]
    public void PendingPromisePreventsCallingUntilItsDueDateIsMissed()
    {
        var debtCase = CreateActiveCase();
        debtCase.RecordCallOutcome(true, true, PaymentPromiseOutcome.Pending);

        Assert.That(
            debtCase.IsDialerEligible(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 1)),
            Is.False);
        Assert.That(
            debtCase.IsDialerEligible(new DateOnly(2026, 2, 2), new DateOnly(2026, 2, 1)),
            Is.True);

        debtCase.MarkPaymentPromiseBroken();

        Assert.That(
            debtCase.OperationalStatus,
            Is.EqualTo(DebtCaseOperationalStatus.PromiseToPayBroken));
    }

    [Test]
    public void QueueEntryRequiresAnActiveCaseAssignedToTheNegotiator()
    {
        var debtCase = CreateActiveCase();

        var queueEntry = DialerQueueEntry.Add(
            Guid.NewGuid(),
            "negotiator-1",
            debtCase,
            DateTimeOffset.UtcNow);

        Assert.That(queueEntry.DebtCaseId, Is.EqualTo(debtCase.Id));
        Assert.That(queueEntry.NegotiatorId, Is.EqualTo("negotiator-1"));

        Assert.Throws<InvalidOperationException>(() =>
            DialerQueueEntry.Add(
                Guid.NewGuid(),
                "another-negotiator",
                debtCase,
                DateTimeOffset.UtcNow));
    }

    private static Negotiator CreateNegotiator() =>
        Negotiator.CreateOrSynchronize(
            "negotiator-1",
            "agent",
            "Test",
            "Agent",
            isActive: true,
            DateTimeOffset.UtcNow);

    private static DialerCall CreateCall()
    {
        var startedAt = DateTimeOffset.UtcNow;
        return DialerCall.Start(
            Guid.NewGuid(),
            "negotiator-1",
            CreateActiveCase(),
            startedAt);
    }

    private static DebtCase CreateActiveCase()
    {
        var debtCase = DebtCase.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "external-1",
            "document-1",
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 2, 1),
            new Debtor("Test Debtor", "1234567890", []));
        debtCase.AssignNegotiator("negotiator-1");
        debtCase.Activate(DateTimeOffset.UtcNow);
        return debtCase;
    }
}
