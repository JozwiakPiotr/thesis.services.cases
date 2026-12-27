using CasesApp.ApiService.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CasesApp.ApiService.Features.DebtCases.AssignNegotiator;

public static class Endpoint
{
    public static void Map(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPut(
                "/api/cases/{caseNumber}/negotiator",
                async Task<Results<NoContent, NotFound, Conflict<string>>> (
                    string caseNumber,
                    Request request,
                    DebtCaseDbContext dbContext,
                    CancellationToken cancellationToken) =>
                {
                    var debtCase = await dbContext.DebtCases
                        .SingleOrDefaultAsync(
                            item => item.CaseNumber == caseNumber,
                            cancellationToken);
                    if (debtCase is null)
                    {
                        return TypedResults.NotFound();
                    }

                    var negotiatorIsActive = await dbContext.Negotiators
                        .AnyAsync(
                            item => item.KeycloakUserId == request.KeycloakUserId && item.IsActive,
                            cancellationToken);
                    if (!negotiatorIsActive)
                    {
                        return TypedResults.Conflict(
                            "The selected negotiator is not active in Keycloak.");
                    }

                    debtCase.AssignNegotiator(request.KeycloakUserId);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    return TypedResults.NoContent();
                })
            .WithName("AssignNegotiator")
            .WithSummary("Assigns an active negotiator to a debt case")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces<string>(StatusCodes.Status409Conflict)
            .RequireAuthorization("Managers");
    }
}

/// <summary>Payload for assigning a negotiator to a debt case.</summary>
public sealed record Request
{
    /// <summary>The stable Keycloak user ID of the negotiator.</summary>
    public required string KeycloakUserId { get; init; }
}
