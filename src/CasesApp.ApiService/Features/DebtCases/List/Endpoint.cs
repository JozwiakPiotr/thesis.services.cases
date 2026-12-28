using CasesApp.ApiService.Domain;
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
                    string? caseNumber,
                    bool? assignedToMe,
                    bool? activeOnly,
                    int? page,
                    int? pageSize,
                    ClaimsPrincipal user,
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    if (!KeycloakGroupClaims.IsMemberOf(user, "managers")
                        && KeycloakGroupClaims.GetUserId(user) is null)
                    {
                        return TypedResults.Forbid();
                    }

                    var query = BuildQuery(
                        dbContext.DebtCases.AsNoTracking(),
                        dbContext.Negotiators.AsNoTracking(),
                        user,
                        assignedToMe == true,
                        caseNumber,
                        activeOnly == true,
                        status,
                        systemEntryDateFrom,
                        systemEntryDateTo,
                        casePrefix);

                    var currentPage = page is < 1 or null ? 1 : page.Value;
                    var currentPageSize = pageSize is > 100 or < 1 or null
                        ? 20
                        : pageSize.Value;

                    var totalItems = await query.CountAsync(cancellationToken);
                    var totalPages = (int)Math.Ceiling(totalItems / (double)currentPageSize);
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
                        totalPages));
                })
            .WithName("GetCases")
            .WithSummary("Searches visible debt cases")
            .WithDescription(
                "Filters cases by identifier, lifecycle status, date, and assignment to the current user. Managers can optionally limit results to cases assigned to their own user ID. Negotiators are always restricted to their own assignments.")
            .Produces<CasePage>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status403Forbidden)
            .RequireAuthorization("CaseReaders");
    }

    internal static IQueryable<DebtCase> BuildQuery(
        IQueryable<DebtCase> cases,
        IQueryable<Negotiator> negotiators,
        ClaimsPrincipal user,
        bool assignedToMe,
        string? caseNumber,
        bool activeOnly,
        string? status,
        DateOnly? systemEntryDateFrom,
        DateOnly? systemEntryDateTo,
        string? casePrefix)
    {
        var isManager = KeycloakGroupClaims.IsMemberOf(user, "managers");
        var query = cases;
        if (!isManager)
        {
            var negotiatorId = KeycloakGroupClaims.GetUserId(user);
            if (negotiatorId is null)
            {
                return query.Where(_ => false);
            }

            query = query.Where(item =>
                item.NegotiatorId == negotiatorId
                && negotiators.Any(negotiator =>
                    negotiator.KeycloakUserId == negotiatorId
                    && negotiator.IsActive));
        }

        if (assignedToMe)
        {
            var userId = KeycloakGroupClaims.GetUserId(user);
            if (userId is null)
            {
                return query.Where(_ => false);
            }

            query = query.Where(item => item.NegotiatorId == userId);
        }

        if (!string.IsNullOrWhiteSpace(caseNumber))
        {
            var identifier = caseNumber.Trim().ToUpperInvariant();
            query = query.Where(item => item.CaseNumber.ToUpper().Contains(identifier));
        }

        if (activeOnly)
        {
            query = query.Where(item => item.LifecycleStatus == DebtCaseLifecycleStatus.Active);
        }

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

        return query;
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
