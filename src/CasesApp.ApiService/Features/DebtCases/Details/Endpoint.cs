using CasesApp.ApiService.Infrastructure.Keycloak;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace CasesApp.ApiService.Features.DebtCases.Details;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/cases/{caseNumber}",
                async Task<Results<Ok<DebtCaseDetailResponse>, NotFound, ForbidHttpResult>> (
                    string caseNumber,
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var query = dbContext.DebtCases
                        .AsNoTracking()
                        .Where(item => item.CaseNumber == caseNumber);

                    if (!KeycloakGroupClaims.IsMemberOf(user, "managers"))
                    {
                        var negotiatorId = KeycloakGroupClaims.GetUserId(user);
                        if (negotiatorId is null)
                        {
                            return TypedResults.Forbid();
                        }

                        query = query.Where(item =>
                            item.NegotiatorId == negotiatorId
                            && dbContext.Negotiators.Any(negotiator =>
                                negotiator.KeycloakUserId == negotiatorId
                                && negotiator.IsActive));
                    }

                    var debtCase = await query
                        .Include(item => item.Debtor)
                        .ThenInclude(debtor => debtor.Addresses)
                        .SingleOrDefaultAsync(cancellationToken);

                    if (debtCase is null)
                    {
                        return TypedResults.NotFound();
                    }

                    return TypedResults.Ok(new DebtCaseDetailResponse(
                        debtCase.Id,
                        debtCase.CaseNumber,
                        debtCase.CreditorId,
                        debtCase.ExternalReferenceNumber,
                        debtCase.DocumentNumber,
                        debtCase.IssueDate,
                        debtCase.DueDate,
                        DateOnly.FromDateTime(debtCase.CreatedAt.DateTime),
                        debtCase.LifecycleStatus.ToString(),
                        debtCase.OperationalStatus.ToString(),
                        debtCase.ActivatedAt,
                        debtCase.ClosedAt,
                        debtCase.ClosureReason?.ToString(),
                        debtCase.NegotiatorId,
                        new DebtorDetailResponse(
                            debtCase.Debtor.Type,
                            debtCase.Debtor.Name,
                            debtCase.Debtor.TaxId,
                            debtCase.Debtor.Addresses
                                .Select(address => new DebtorAddressResponse(
                                    address.Country,
                                    address.City,
                                    address.PostalCode,
                                    address.Street,
                                    address.BuildingNumber,
                                    address.ApartmentNumber))
                                .ToList())));
                })
            .WithName("GetCaseDetails")
            .WithSummary("Gets a debt case and debtor details by case number")
            .Produces<DebtCaseDetailResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status403Forbidden)
            .RequireAuthorization("CaseReaders");
    }
}

/// <summary>Detailed information about a debt case.</summary>
public sealed record DebtCaseDetailResponse(
    Guid CaseId,
    string CaseNumber,
    Guid CreditorId,
    string ExternalReferenceNumber,
    string DocumentNumber,
    DateOnly IssueDate,
    DateOnly DueDate,
    DateOnly SystemEntryDate,
    string LifecycleStatus,
    string OperationalStatus,
    DateTimeOffset? ActivatedAt,
    DateTimeOffset? ClosedAt,
    string? ClosureReason,
    string? NegotiatorId,
    DebtorDetailResponse Debtor);

/// <summary>Identity and addresses recorded for a case debtor.</summary>
public sealed record DebtorDetailResponse(
    string Type,
    string Name,
    string TaxId,
    IReadOnlyList<DebtorAddressResponse> Addresses);

/// <summary>A postal address recorded for a case debtor.</summary>
public sealed record DebtorAddressResponse(
    string Country,
    string City,
    string PostalCode,
    string? Street,
    string BuildingNumber,
    string? ApartmentNumber);
