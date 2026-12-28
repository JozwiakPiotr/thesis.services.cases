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
        Availability = NegotiatorAvailability.Unavailable;
    }

    public string KeycloakUserId { get; private set; } = null!;
    public string Username { get; private set; } = null!;
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public bool IsActive { get; private set; }
    public DateTimeOffset LastSynchronizedAt { get; private set; }
    public NegotiatorAvailability Availability { get; private set; }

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
        if (!isActive)
        {
            Availability = NegotiatorAvailability.Unavailable;
        }

        LastSynchronizedAt = synchronizedAt;
    }

    public void Deactivate(DateTimeOffset synchronizedAt)
    {
        IsActive = false;
        Availability = NegotiatorAvailability.Unavailable;
        LastSynchronizedAt = synchronizedAt;
    }

    public void SetAvailability(NegotiatorAvailability availability)
    {
        if (!Enum.IsDefined(availability))
        {
            throw new ArgumentOutOfRangeException(nameof(availability));
        }

        if (!IsActive)
        {
            throw new InvalidOperationException("An inactive negotiator cannot change availability.");
        }

        Availability = availability;
    }

    public void StartCall()
    {
        if (!IsActive || Availability != NegotiatorAvailability.Ready)
        {
            throw new InvalidOperationException("The negotiator is not ready to start a call.");
        }

        Availability = NegotiatorAvailability.Unavailable;
    }

    public void EndCall()
    {
        Availability = IsActive
            ? NegotiatorAvailability.Ready
            : NegotiatorAvailability.Unavailable;
    }
}
