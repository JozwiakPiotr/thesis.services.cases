using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Features.Negotiators.List;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(
                "/api/negotiators",
                async Task<Ok<IReadOnlyList<NegotiatorResponse>>> (
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var negotiators = await dbContext.Negotiators
                        .AsNoTracking()
                        .Where(item => item.IsActive)
                        .OrderBy(item => item.LastName)
                        .ThenBy(item => item.FirstName)
                        .ThenBy(item => item.Username)
                        .Select(item => new
                        {
                            item.KeycloakUserId,
                            item.Username,
                            item.FirstName,
                            item.LastName
                        })
                        .ToListAsync(cancellationToken);

                    IReadOnlyList<NegotiatorResponse> response = negotiators
                        .Select(item =>
                        {
                            var displayName = $"{item.FirstName} {item.LastName}".Trim();
                            return new NegotiatorResponse(
                                item.KeycloakUserId,
                                item.Username,
                                string.IsNullOrEmpty(displayName) ? item.Username : displayName);
                        })
                        .ToArray();

                    return TypedResults.Ok(response);
                })
            .WithName("GetNegotiators")
            .WithSummary("Gets active negotiators available for case assignment")
            .Produces<IReadOnlyList<NegotiatorResponse>>(StatusCodes.Status200OK)
            .RequireAuthorization("Managers");
    }
}

/// <summary>Negotiator available for assignment to a debt case.</summary>
public sealed record NegotiatorResponse(
    string KeycloakUserId,
    string Username,
    string DisplayName);
