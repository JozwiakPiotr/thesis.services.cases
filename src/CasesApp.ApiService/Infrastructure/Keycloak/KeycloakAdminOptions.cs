namespace CasesApp.ApiService.Infrastructure.Keycloak;

public sealed class KeycloakAdminOptions
{
    public string BaseAddress { get; init; } = string.Empty;
    public string? CaCertificatePath { get; init; }
    public string Realm { get; init; } = "cases";
    public string ClientId { get; init; } = string.Empty;
    public string ClientSecret { get; init; } = string.Empty;
    public string NegotiatorsGroup { get; init; } = "negotiators";
}

public sealed class NegotiatorSyncOptions
{
    public int IntervalMinutes { get; init; } = 5;
}
