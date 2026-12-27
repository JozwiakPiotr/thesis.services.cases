using CasesApp.ApiService.Infrastructure.Keycloak;
using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;

namespace CasesApp.ApiService.Features.DebtCases.List;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/cases",
                async Task<Results<Ok<CasePage>, ForbidHttpResult>> (
                    string? status,
                    DateOnly? systemEntryDateFrom,
                    DateOnly? systemEntryDateTo,
                    string? casePrefix,
                    int? page,
                    int? pageSize,
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var isManager = KeycloakGroupClaims.IsMemberOf(user, "managers");
                    var query = dbContext.DebtCases.AsNoTracking();
                    if (!isManager)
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

                    var currentPage = page is < 1 or null ? 1 : page.Value;
                    var currentPageSize = pageSize is > 100 or < 1 or null
                        ? 20
                        : pageSize.Value;

                    if (status is not null)
                    {
                        query = query.Where(item =>
                            item.LifecycleStatus.ToString() == status);
                    }

                    if (systemEntryDateFrom is not null)
                    {
                        query = query.Where(item =>
                            item.CreatedAt >= systemEntryDateFrom.Value.ToDateTime(TimeOnly.MinValue));
                    }

                    if (systemEntryDateTo is not null)
                    {
                        query = query.Where(item =>
                            item.CreatedAt < systemEntryDateTo.Value.AddDays(1)
                                .ToDateTime(TimeOnly.MinValue));
                    }

                    if (casePrefix is not null)
                    {
                        query = query.Where(item =>
                            item.CaseNumber.StartsWith(casePrefix));
                    }

                    var totalItems = await query.CountAsync(cancellationToken);
                    var items = await query
                        .OrderBy(item => item.CaseNumber)
                        .Skip((currentPage - 1) * currentPageSize)
                        .Take(currentPageSize)
                        .Select(item => new DebtCaseResponse(
                            item.CaseNumber,
                            item.LifecycleStatus.ToString(),
                            DateOnly.FromDateTime(item.CreatedAt.DateTime),
                            item.NegotiatorId))
                        .ToListAsync(cancellationToken);

                    return TypedResults.Ok(new CasePage(
                        items,
                        currentPage,
                        currentPageSize,
                        totalItems,
                        (int)Math.Ceiling(totalItems / (double)currentPageSize)));
                })
            .WithName("GetCases")
            .WithSummary("Gets debt cases")
            .Produces<CasePage>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status403Forbidden)
            .RequireAuthorization("CaseReaders");
    }
}

public sealed record CasePage(
    IReadOnlyList<DebtCaseResponse> Items,
    int Page,
    int PageSize,
    int TotalItems,
    int TotalPages);

public sealed record DebtCaseResponse(
    string CaseNumber,
    string Status,
    DateOnly SystemEntryDate,
    string? NegotiatorId);
