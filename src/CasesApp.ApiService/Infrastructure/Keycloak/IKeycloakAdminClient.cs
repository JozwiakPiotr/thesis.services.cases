namespace CasesApp.ApiService.Infrastructure.Keycloak;

public interface IKeycloakAdminClient
{
    Task<IReadOnlyList<KeycloakUser>> GetGroupMembersAsync(
        string groupName,
        CancellationToken cancellationToken);
}

public sealed record KeycloakUser(
    string Id,
    string Username,
    string? FirstName,
    string? LastName,
    bool Enabled);
