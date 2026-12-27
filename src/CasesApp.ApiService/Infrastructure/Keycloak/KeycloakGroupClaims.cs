using System.Security.Claims;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

public static class KeycloakGroupClaims
{
    public static bool IsMemberOf(ClaimsPrincipal user, string groupName) =>
        user.FindAll("groups")
            .Any(claim => string.Equals(
                claim.Value.Trim('/').Split('/').Last(),
                groupName,
                StringComparison.OrdinalIgnoreCase));

    public static string? GetUserId(ClaimsPrincipal user) =>
        user.FindFirst("sub")?.Value
        ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
