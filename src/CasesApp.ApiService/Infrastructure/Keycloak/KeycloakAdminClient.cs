using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

public sealed class KeycloakAdminClient(
    HttpClient httpClient,
    IOptions<KeycloakAdminOptions> options) : IKeycloakAdminClient
{
    private const int PageSize = 100;
    private readonly KeycloakAdminOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _tokenExpiresAt;

    public async Task<IReadOnlyList<KeycloakUser>> GetGroupMembersAsync(
        string groupName,
        CancellationToken cancellationToken)
    {
        var realmPath = $"admin/realms/{Uri.EscapeDataString(_options.Realm)}";
        var groups = await GetPagedAsync<KeycloakGroup>(
            $"{realmPath}/groups",
            cancellationToken);
        var matchingGroups = groups
            .Where(group => string.Equals(group.Name, groupName, StringComparison.Ordinal))
            .ToArray();

        var groupId = matchingGroups.Length == 1 ? matchingGroups[0].Id : null;
        if (string.IsNullOrWhiteSpace(groupId))
        {
            throw new InvalidOperationException(
                $"Expected exactly one Keycloak group named '{groupName}', found {matchingGroups.Length}.");
        }

        var users = await GetPagedAsync<KeycloakUserRepresentation>(
            $"{realmPath}/groups/{Uri.EscapeDataString(groupId)}/members",
            cancellationToken);

        return users
            .Select(user =>
            {
                if (string.IsNullOrWhiteSpace(user.Id) || string.IsNullOrWhiteSpace(user.Username))
                {
                    throw new InvalidOperationException(
                        $"Keycloak returned a group member without an ID or username for group '{groupName}'.");
                }

                return new KeycloakUser(
                    user.Id,
                    user.Username,
                    user.FirstName,
                    user.LastName,
                    user.Enabled);
            })
            .ToArray();
    }

    private async Task<List<T>> GetPagedAsync<T>(
        string path,
        CancellationToken cancellationToken)
    {
        var items = new List<T>();

        for (var first = 0; ; first += PageSize)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get,
                new Uri(
                    EnsureTrailingSlash(_options.BaseAddress),
                    $"{path}?first={first}&max={PageSize}"));
            request.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", await GetAccessTokenAsync(cancellationToken));

            using var response = await httpClient.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            var page = await response.Content.ReadFromJsonAsync<List<T>>(cancellationToken)
                ?? throw new InvalidOperationException("Keycloak returned an empty response body.");
            items.AddRange(page);

            if (page.Count < PageSize)
            {
                return items;
            }
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null && _tokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(30))
        {
            return _accessToken;
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is not null && _tokenExpiresAt > DateTimeOffset.UtcNow.AddSeconds(30))
            {
                return _accessToken;
            }

            var tokenUri = new Uri(
                EnsureTrailingSlash(_options.BaseAddress),
                $"realms/{Uri.EscapeDataString(_options.Realm)}/protocol/openid-connect/token");
            using var response = await httpClient.PostAsync(
                tokenUri,
                new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["grant_type"] = "client_credentials",
                    ["client_id"] = _options.ClientId,
                    ["client_secret"] = _options.ClientSecret
                }),
                cancellationToken);
            response.EnsureSuccessStatusCode();

            var token = await response.Content.ReadFromJsonAsync<KeycloakTokenResponse>(cancellationToken)
                ?? throw new InvalidOperationException("Keycloak returned an empty token response.");
            if (string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
            {
                throw new InvalidOperationException("Keycloak returned an invalid client access token.");
            }

            _accessToken = token.AccessToken;
            _tokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(token.ExpiresIn);
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static Uri EnsureTrailingSlash(string value) =>
        new(value.EndsWith("/", StringComparison.Ordinal) ? value : $"{value}/");

    private sealed record KeycloakGroup(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("name")] string? Name);

    private sealed record KeycloakUserRepresentation(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("username")] string? Username,
        [property: JsonPropertyName("firstName")] string? FirstName,
        [property: JsonPropertyName("lastName")] string? LastName,
        [property: JsonPropertyName("enabled")] bool Enabled);

    private sealed record KeycloakTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);
}
