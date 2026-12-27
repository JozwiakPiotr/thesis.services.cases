namespace CasesApp.ApiService.Domain;

public sealed class Negotiator
{
    private Negotiator()
    {
    }

    private Negotiator(
        string keycloakUserId,
        string username,
        string firstName,
        string lastName,
        bool isActive,
        DateTimeOffset lastSynchronizedAt)
    {
        KeycloakUserId = keycloakUserId;
        Username = username;
        FirstName = firstName;
        LastName = lastName;
        IsActive = isActive;
        LastSynchronizedAt = lastSynchronizedAt;
    }

    public string KeycloakUserId { get; private set; } = null!;
    public string Username { get; private set; } = null!;
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset LastSynchronizedAt { get; private set; }

    public static Negotiator CreateOrSynchronize(
        string keycloakUserId,
        string username,
        string? firstName,
        string? lastName,
        bool isActive,
        DateTimeOffset synchronizedAt) =>
        new(
            keycloakUserId,
            username,
            firstName ?? string.Empty,
            lastName ?? string.Empty,
            isActive,
            synchronizedAt);

    public void Synchronize(
        string username,
        string? firstName,
        string? lastName,
        bool isActive,
        DateTimeOffset synchronizedAt)
    {
        Username = username;
        FirstName = firstName ?? string.Empty;
        LastName = lastName ?? string.Empty;
        IsActive = isActive;
        LastSynchronizedAt = synchronizedAt;
    }

    public void Deactivate(DateTimeOffset synchronizedAt)
    {
        IsActive = false;
        LastSynchronizedAt = synchronizedAt;
    }
}
