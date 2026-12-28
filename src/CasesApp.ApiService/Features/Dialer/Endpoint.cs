using System.Security.Claims;
using CasesApp.ApiService.Domain;
using CasesApp.ApiService.Features.Dialer.Domain;
using CasesApp.ApiService.Features.Dialer.Services;
using CasesApp.ApiService.Infrastructure.Keycloak;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Features.Dialer;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/dialer",
                async Task<Results<Ok<DialerOverviewResponse>, ForbidHttpResult>> (
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    TimeProvider timeProvider,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var negotiator = await dbContext.Negotiators
                        .AsNoTracking()
                        .SingleOrDefaultAsync(
                            item => item.KeycloakUserId == negotiatorId && item.IsActive,
                            cancellationToken);
                    if (negotiator is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var currentDate = DateOnly.FromDateTime(
                        timeProvider.GetUtcNow().UtcDateTime);
                    var assignedCases = await dbContext.DebtCases
                        .AsNoTracking()
                        .Include(item => item.Debtor)
                        .Where(item =>
                            item.NegotiatorId == negotiatorId
                            && item.LifecycleStatus == DebtCaseLifecycleStatus.Active
                            && (item.OperationalStatus
                                    != DebtCaseOperationalStatus.PromiseToPayActive
                                || dbContext.DialerCalls.Any(call =>
                                    call.DebtCaseId == item.Id
                                    && call.PaymentPromiseMade == true
                                    && call.PaymentPromiseOutcome == PaymentPromiseOutcome.Pending
                                    && call.PaymentPromiseDueDate < currentDate)))
                        .OrderBy(item => item.CaseNumber)
                        .ToListAsync(cancellationToken);

                    var queuedCases = await dbContext.DialerQueueEntries
                        .AsNoTracking()
                        .Where(item =>
                            item.NegotiatorId == negotiatorId
                            && item.DebtCase.NegotiatorId == negotiatorId
                            && item.DebtCase.LifecycleStatus == DebtCaseLifecycleStatus.Active
                            && (item.DebtCase.OperationalStatus
                                    != DebtCaseOperationalStatus.PromiseToPayActive
                                || dbContext.DialerCalls.Any(call =>
                                    call.DebtCaseId == item.DebtCaseId
                                    && call.PaymentPromiseMade == true
                                    && call.PaymentPromiseOutcome == PaymentPromiseOutcome.Pending
                                    && call.PaymentPromiseDueDate < currentDate)))
                        .OrderBy(item => item.AddedAt)
                        .Select(item => new QueuedCaseResponse(
                            item.DebtCase.CaseNumber,
                            item.DebtCase.ExternalReferenceNumber,
                            item.DebtCase.DueDate,
                            item.DebtCase.Debtor.Name,
                            item.AddedAt))
                        .ToListAsync(cancellationToken);

                    var activeCall = await dbContext.DialerCalls
                        .AsNoTracking()
                        .Include(item => item.DebtCase)
                        .ThenInclude(item => item.Debtor)
                        .ThenInclude(item => item.Addresses)
                        .SingleOrDefaultAsync(
                            item => item.NegotiatorId == negotiatorId && item.EndedAt == null,
                            cancellationToken);

                    return TypedResults.Ok(new DialerOverviewResponse(
                        negotiator.Availability.ToString(),
                        activeCall is null ? null : ToCallResponse(activeCall),
                        assignedCases
                            .Select(item => new AvailableCaseResponse(
                                item.CaseNumber,
                                item.ExternalReferenceNumber,
                                item.DueDate,
                                item.Debtor.Name))
                            .ToArray(),
                        queuedCases));
                })
            .WithName("GetDialerOverview")
            .WithSummary("Gets the negotiator's availability, active call, and assigned cases")
            .WithDescription("Only returns cases assigned to the authenticated negotiator.")
            .Produces<DialerOverviewResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status403Forbidden)
            .RequireAuthorization("Negotiators");

        endpoints.MapPut(
                "/api/dialer/availability",
                async Task<Results<NoContent, ForbidHttpResult, Conflict<string>, BadRequest<string>>> (
                    AvailabilityRequest request,
                    ClaimsPrincipal user,
                    IDialerService dialerService,
                    CancellationToken cancellationToken) =>
                {
                    if (!Enum.GetNames<NegotiatorAvailability>()
                            .Contains(request.Availability, StringComparer.OrdinalIgnoreCase)
                        || !Enum.TryParse<NegotiatorAvailability>(
                            request.Availability,
                            ignoreCase: true,
                            out var availability))
                    {
                        return TypedResults.BadRequest(
                            "Availability must be Ready or Unavailable.");
                    }

                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var result = await dialerService.SetAvailabilityAsync(
                        negotiatorId,
                        availability,
                        cancellationToken);
                    return result.Status switch
                    {
                        DialerCommandStatus.Success => TypedResults.NoContent(),
                        DialerCommandStatus.Forbidden => TypedResults.Forbid(),
                        DialerCommandStatus.Conflict => TypedResults.Conflict(result.Message!),
                        _ => TypedResults.BadRequest(result.Message ?? "Invalid availability.")
                    };
                })
            .WithName("SetDialerAvailability")
            .WithSummary("Sets the authenticated negotiator's availability")
            .WithDescription("Availability cannot be changed while a simulated call is active.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces(StatusCodes.Status403Forbidden)
            .RequireAuthorization("Negotiators");

        endpoints.MapPost(
                "/api/dialer/queue",
                async Task<Results<
                    Created<QueueCaseResponse>,
                    NotFound,
                    ForbidHttpResult,
                    Conflict<string>,
                    BadRequest<string>>> (
                    QueueCaseRequest request,
                    ClaimsPrincipal user,
                    IDialerService dialerService,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var result = await dialerService.AddToQueueAsync(
                        negotiatorId,
                        request.CaseNumber,
                        cancellationToken);
                    return result.Status switch
                    {
                        DialerCommandStatus.Success => TypedResults.Created(
                            $"/api/dialer/queue/{Uri.EscapeDataString(request.CaseNumber)}",
                            new QueueCaseResponse(
                                request.CaseNumber,
                                result.QueuedAt!.Value)),
                        DialerCommandStatus.NotFound => TypedResults.NotFound(),
                        DialerCommandStatus.Forbidden => TypedResults.Forbid(),
                        DialerCommandStatus.Conflict => TypedResults.Conflict(result.Message!),
                        _ => TypedResults.BadRequest(result.Message ?? "Invalid case number.")
                    };
                })
            .WithName("QueueCaseForDialing")
            .WithSummary("Adds an assigned active case to the authenticated negotiator's dialing queue")
            .WithDescription("Cases with an unbroken payment promise cannot be queued until the promised payment date has passed.")
            .Produces<QueueCaseResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .RequireAuthorization("Negotiators");

        endpoints.MapGet(
                "/api/dialer/queue/{caseNumber}",
                async Task<Results<Ok<QueueCaseResponse>, NotFound, ForbidHttpResult>> (
                    string caseNumber,
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    TimeProvider timeProvider,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var isActiveNegotiator = await dbContext.Negotiators
                        .AnyAsync(
                            item => item.KeycloakUserId == negotiatorId && item.IsActive,
                            cancellationToken);
                    if (!isActiveNegotiator)
                    {
                        return TypedResults.Forbid();
                    }

                    var currentDate = DateOnly.FromDateTime(
                        timeProvider.GetUtcNow().UtcDateTime);
                    var queuedCase = await dbContext.DialerQueueEntries
                        .AsNoTracking()
                        .Where(
                            item => item.NegotiatorId == negotiatorId
                                && item.DebtCase.CaseNumber == caseNumber
                                && item.DebtCase.NegotiatorId == negotiatorId
                                && item.DebtCase.LifecycleStatus == DebtCaseLifecycleStatus.Active
                                && (item.DebtCase.OperationalStatus
                                        != DebtCaseOperationalStatus.PromiseToPayActive
                                    || dbContext.DialerCalls.Any(call =>
                                        call.DebtCaseId == item.DebtCaseId
                                        && call.PaymentPromiseMade == true
                                        && call.PaymentPromiseOutcome == PaymentPromiseOutcome.Pending
                                        && call.PaymentPromiseDueDate < currentDate)))
                        .Select(item => new QueueCaseResponse(
                            item.DebtCase.CaseNumber,
                            item.AddedAt))
                        .SingleOrDefaultAsync(
                            cancellationToken);
                    return queuedCase is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(queuedCase);
                })
            .WithName("GetQueuedCaseForDialing")
            .WithSummary("Gets a case in the authenticated negotiator's dialing queue")
            .Produces<QueueCaseResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .RequireAuthorization("Negotiators");

        endpoints.MapDelete(
                "/api/dialer/queue/{caseNumber}",
                async Task<Results<NoContent, NotFound, ForbidHttpResult, BadRequest<string>>> (
                    string caseNumber,
                    ClaimsPrincipal user,
                    IDialerService dialerService,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var result = await dialerService.RemoveFromQueueAsync(
                        negotiatorId,
                        caseNumber,
                        cancellationToken);
                    return result.Status switch
                    {
                        DialerCommandStatus.Success => TypedResults.NoContent(),
                        DialerCommandStatus.NotFound => TypedResults.NotFound(),
                        DialerCommandStatus.Forbidden => TypedResults.Forbid(),
                        _ => TypedResults.BadRequest(result.Message ?? "Invalid case number.")
                    };
                })
            .WithName("RemoveCaseFromDialingQueue")
            .WithSummary("Removes an assigned case from the authenticated negotiator's dialing queue")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .RequireAuthorization("Negotiators");

        endpoints.MapPost(
                "/api/dialer/calls",
                async Task<Results<
                    Created<CallStartedResponse>,
                    NotFound,
                    ForbidHttpResult,
                    Conflict<string>,
                    BadRequest<string>>> (
                    StartCallRequest request,
                    ClaimsPrincipal user,
                    IDialerService dialerService,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var result = await dialerService.StartCallAsync(
                        negotiatorId,
                        request.CaseNumber,
                        cancellationToken);
                    return result.Status switch
                    {
                        DialerCommandStatus.Success => TypedResults.Created(
                            $"/api/dialer/calls/{result.CallId}",
                            new CallStartedResponse(result.CallId!.Value)),
                        DialerCommandStatus.NotFound => TypedResults.NotFound(),
                        DialerCommandStatus.Forbidden => TypedResults.Forbid(),
                        DialerCommandStatus.Conflict => TypedResults.Conflict(result.Message!),
                        _ => TypedResults.BadRequest(result.Message ?? "Invalid case number.")
                    };
                })
            .WithName("StartSimulatedCall")
            .WithSummary("Starts a simulated call for an assigned active case")
            .WithDescription("Starting a call marks the authenticated negotiator unavailable.")
            .Produces<CallStartedResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .RequireAuthorization("Negotiators");

        endpoints.MapGet(
                "/api/dialer/calls/{id:guid}",
                async Task<Results<Ok<CallResponse>, NotFound, ForbidHttpResult>> (
                    Guid id,
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var isActiveNegotiator = await dbContext.Negotiators
                        .AnyAsync(
                            item => item.KeycloakUserId == negotiatorId && item.IsActive,
                            cancellationToken);
                    if (!isActiveNegotiator)
                    {
                        return TypedResults.Forbid();
                    }

                    var call = await dbContext.DialerCalls
                        .AsNoTracking()
                        .Include(item => item.DebtCase)
                        .ThenInclude(item => item.Debtor)
                        .ThenInclude(item => item.Addresses)
                        .SingleOrDefaultAsync(
                            item => item.Id == id && item.NegotiatorId == negotiatorId,
                            cancellationToken);
                    return call is null
                        ? TypedResults.NotFound()
                        : TypedResults.Ok(ToCallResponse(call));
                })
            .WithName("GetSimulatedCall")
            .WithSummary("Gets a call owned by the authenticated negotiator")
            .Produces<CallResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .RequireAuthorization("Negotiators");

        endpoints.MapPost(
                "/api/dialer/calls/{id:guid}/end",
                async Task<Results<
                    NoContent,
                    NotFound,
                    ForbidHttpResult,
                    Conflict<string>,
                    BadRequest<string>>> (
                    Guid id,
                    EndCallRequest request,
                    ClaimsPrincipal user,
                    IDialerService dialerService,
                    CancellationToken cancellationToken) =>
                {
                    var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                    if (negotiatorId is null)
                    {
                        return TypedResults.Forbid();
                    }

                    PaymentPromiseOutcome? outcome = null;
                    if (request.PaymentPromiseOutcome is not null
                        && (!Enum.GetNames<PaymentPromiseOutcome>()
                                .Contains(
                                    request.PaymentPromiseOutcome,
                                    StringComparer.OrdinalIgnoreCase)
                            || !Enum.TryParse(
                                request.PaymentPromiseOutcome,
                                ignoreCase: true,
                                out PaymentPromiseOutcome parsedOutcome)))
                    {
                        return TypedResults.BadRequest(
                            "Payment promise outcome must be Pending, Fulfilled, or Broken.");
                    }
                    else if (request.PaymentPromiseOutcome is not null)
                    {
                        outcome = Enum.Parse<PaymentPromiseOutcome>(
                            request.PaymentPromiseOutcome,
                            ignoreCase: true);
                    }

                    var result = await dialerService.EndCallAsync(
                        negotiatorId,
                        id,
                        request.ContactMade,
                        request.PaymentPromiseMade,
                        request.PaymentPromiseDueDate,
                        outcome,
                        request.Notes,
                        cancellationToken);
                    return result.Status switch
                    {
                        DialerCommandStatus.Success => TypedResults.NoContent(),
                        DialerCommandStatus.NotFound => TypedResults.NotFound(),
                        DialerCommandStatus.Forbidden => TypedResults.Forbid(),
                        DialerCommandStatus.Conflict => TypedResults.Conflict(result.Message!),
                        _ => TypedResults.BadRequest(result.Message ?? "Invalid call details.")
                    };
                })
            .WithName("EndSimulatedCall")
            .WithSummary("Ends an owned simulated call and records its outcome and notes")
            .WithDescription("A promise implies debtor contact and requires a due date plus Pending, Fulfilled, or Broken outcome.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status403Forbidden)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status409Conflict)
            .Produces<string>(StatusCodes.Status400BadRequest)
            .RequireAuthorization("Negotiators");
    }

    private static CallResponse ToCallResponse(DialerCall call) =>
        new(
            call.Id,
            call.StartedAt,
            call.EndedAt,
            call.ContactMade,
            call.PaymentPromiseMade,
            call.PaymentPromiseDueDate,
            call.PaymentPromiseOutcome?.ToString(),
            call.Notes,
            new CaseDetailsResponse(
                call.DebtCase.CaseNumber,
                call.DebtCase.ExternalReferenceNumber,
                call.DebtCase.DocumentNumber,
                call.DebtCase.IssueDate,
                call.DebtCase.DueDate,
                call.DebtCase.LifecycleStatus.ToString(),
                call.DebtCase.Debtor.Name,
                call.DebtCase.Debtor.TaxId,
                call.DebtCase.Debtor.Addresses
                    .Select(address => new CaseAddressResponse(
                        address.Country,
                        address.City,
                        address.PostalCode,
                        address.Street,
                        address.BuildingNumber,
                        address.ApartmentNumber))
                    .ToArray()));
}

/// <summary>Negotiator availability and currently assigned cases for the dialer.</summary>
public sealed record DialerOverviewResponse(
    string Availability,
    CallResponse? ActiveCall,
    IReadOnlyList<AvailableCaseResponse> AvailableCases,
    IReadOnlyList<QueuedCaseResponse> QueuedCases);

/// <summary>Assigned active case available to start a simulated call.</summary>
public sealed record AvailableCaseResponse(
    string CaseNumber,
    string ExternalReferenceNumber,
    DateOnly DueDate,
    string DebtorName);

/// <summary>Active assigned case currently waiting in the negotiator's dialing queue.</summary>
public sealed record QueuedCaseResponse(
    string CaseNumber,
    string ExternalReferenceNumber,
    DateOnly DueDate,
    string DebtorName,
    DateTimeOffset AddedAt);

/// <summary>Case number and queue time of a case added for dialing.</summary>
public sealed record QueueCaseResponse(string CaseNumber, DateTimeOffset AddedAt);

/// <summary>Details of a simulated call and its linked debt case.</summary>
public sealed record CallResponse(
    Guid Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    bool? ContactMade,
    bool? PaymentPromiseMade,
    DateOnly? PaymentPromiseDueDate,
    string? PaymentPromiseOutcome,
    string? Notes,
    CaseDetailsResponse Case);

/// <summary>Case and debtor information visible to its assigned negotiator during a call.</summary>
public sealed record CaseDetailsResponse(
    string CaseNumber,
    string ExternalReferenceNumber,
    string DocumentNumber,
    DateOnly IssueDate,
    DateOnly DueDate,
    string LifecycleStatus,
    string DebtorName,
    string DebtorTaxId,
    IReadOnlyList<CaseAddressResponse> Addresses);

/// <summary>Address associated with the debtor for a case.</summary>
public sealed record CaseAddressResponse(
    string Country,
    string City,
    string PostalCode,
    string? Street,
    string BuildingNumber,
    string? ApartmentNumber);

/// <summary>Payload for changing the authenticated negotiator's availability.</summary>
public sealed record AvailabilityRequest
{
    /// <summary>Must be Ready or Unavailable.</summary>
    public required string Availability { get; init; }
}

/// <summary>Payload for starting a simulated call.</summary>
public sealed record StartCallRequest
{
    /// <summary>Case number assigned to the authenticated negotiator.</summary>
    public required string CaseNumber { get; init; }
}

/// <summary>Payload for adding an assigned active case to the dialing queue.</summary>
public sealed record QueueCaseRequest
{
    /// <summary>Case number assigned to the authenticated negotiator.</summary>
    public required string CaseNumber { get; init; }
}

/// <summary>Identifier of the newly started simulated call.</summary>
public sealed record CallStartedResponse(Guid Id);

/// <summary>Payload for ending a simulated call.</summary>
public sealed record EndCallRequest
{
    /// <summary>Whether the negotiator reached the debtor.</summary>
    public bool ContactMade { get; init; }

    /// <summary>Whether the debtor promised to pay.</summary>
    public bool PaymentPromiseMade { get; init; }

    /// <summary>Due date agreed for the payment, required when a promise was made.</summary>
    public DateOnly? PaymentPromiseDueDate { get; init; }

    /// <summary>Promise status: Pending, Fulfilled, or Broken; required when a promise was made.</summary>
    public string? PaymentPromiseOutcome { get; init; }

    /// <summary>Optional notes, up to 4000 characters.</summary>
    public string? Notes { get; init; }
}
