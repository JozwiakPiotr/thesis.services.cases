using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;

namespace PaymentsApp.ApiService.Infrastructure.Keycloak;

public static class ManagerAuthorization
{
    public const string PolicyName = "Managers";

    public static AuthorizationPolicy CreatePolicy() =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context => IsManager(context.User))
            .Build();

    public static bool IsManager(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && user.FindAll("groups").Any(claim =>
            string.Equals(
                claim.Value.Trim('/').Split('/').LastOrDefault(),
                "managers",
                StringComparison.OrdinalIgnoreCase));
}
