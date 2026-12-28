using CasesApp.ApiService.Domain;

namespace CasesApp.ApiService.Features.Dialer.Services;

public interface IDialerService
{
    Task<DialerCommandResult> SetAvailabilityAsync(
        string negotiatorId,
        NegotiatorAvailability availability,
        CancellationToken cancellationToken);

    Task<DialerCommandResult> StartCallAsync(
        string negotiatorId,
        string caseNumber,
        CancellationToken cancellationToken);

    Task<DialerCommandResult> AddToQueueAsync(
        string negotiatorId,
        string caseNumber,
        CancellationToken cancellationToken);

    Task<DialerCommandResult> RemoveFromQueueAsync(
        string negotiatorId,
        string caseNumber,
        CancellationToken cancellationToken);

    Task<DialerCommandResult> EndCallAsync(
        string negotiatorId,
        Guid callId,
        bool contactMade,
        bool paymentPromiseMade,
        DateOnly? paymentPromiseDueDate,
        PaymentPromiseOutcome? paymentPromiseOutcome,
        string? notes,
        CancellationToken cancellationToken);
}

public enum DialerCommandStatus
{
    Success,
    Forbidden,
    NotFound,
    Conflict,
    InvalidRequest
}

public sealed record DialerCommandResult(
    DialerCommandStatus Status,
    Guid? CallId = null,
    string? Message = null,
    DateTimeOffset? QueuedAt = null);
