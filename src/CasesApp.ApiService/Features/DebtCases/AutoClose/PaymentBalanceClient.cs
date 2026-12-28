using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace CasesApp.ApiService.Features.DebtCases.AutoClose;

public interface IPaymentBalanceClient
{
    Task<PaymentAccountBalance> GetBalanceAsync(Guid caseId, CancellationToken cancellationToken);
}

public sealed class PaymentsBalanceOptions
{
    public string BaseAddress { get; set; } = string.Empty;
    public string KeycloakBackchannelBaseAddress { get; set; } = string.Empty;
    public string KeycloakRealm { get; set; } = "cases";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
}

public sealed record PaymentAccountBalance(
    decimal PrincipalRemaining,
    decimal InterestRemaining,
    decimal CostsRemaining = 0,
    string Currency = "PLN",
    decimal TotalOriginal = 0,
    decimal TotalPaid = 0,
    decimal TotalRemaining = 0);

public sealed class PaymentsBalanceClient(
    HttpClient httpClient,
    IOptions<PaymentsBalanceOptions> options,
    TimeProvider timeProvider) : IPaymentBalanceClient
{
    private readonly PaymentsBalanceOptions _options = options.Value;
    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private string? _accessToken;
    private DateTimeOffset _tokenExpiresAt;

    public async Task<PaymentAccountBalance> GetBalanceAsync(
        Guid caseId,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            new Uri(EnsureTrailingSlash(_options.BaseAddress), $"api/accounts/{caseId}/balance"));
        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                await GetAccessTokenAsync(cancellationToken));

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var balance = await response.Content.ReadFromJsonAsync<AccountBalanceResponse>(
            cancellationToken)
            ?? throw new InvalidOperationException("Payments API returned an empty balance response.");
        if (string.IsNullOrWhiteSpace(balance.Currency)
            || balance.TotalOriginal is null
            || balance.TotalPaid is null
            || balance.TotalRemaining is null)
        {
            throw new InvalidOperationException(
                "Payments API returned incomplete account totals required for commission calculation.");
        }

        return new PaymentAccountBalance(
            balance.Principal.Remaining,
            balance.Interest.Remaining,
            balance.CostsRemaining,
            balance.Currency,
            balance.TotalOriginal.Value,
            balance.TotalPaid.Value,
            balance.TotalRemaining.Value);
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        if (_accessToken is not null && _tokenExpiresAt > timeProvider.GetUtcNow().AddSeconds(30))
        {
            return _accessToken;
        }

        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_accessToken is not null
                && _tokenExpiresAt > timeProvider.GetUtcNow().AddSeconds(30))
            {
                return _accessToken;
            }

            var tokenUri = new Uri(
                EnsureTrailingSlash(_options.KeycloakBackchannelBaseAddress),
                $"realms/{Uri.EscapeDataString(_options.KeycloakRealm)}/protocol/openid-connect/token");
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

            var token = await response.Content.ReadFromJsonAsync<KeycloakTokenResponse>(
                cancellationToken)
                ?? throw new InvalidOperationException("Keycloak returned an empty token response.");
            if (string.IsNullOrWhiteSpace(token.AccessToken) || token.ExpiresIn <= 0)
            {
                throw new InvalidOperationException("Keycloak returned an invalid client access token.");
            }

            _accessToken = token.AccessToken;
            _tokenExpiresAt = timeProvider.GetUtcNow().AddSeconds(token.ExpiresIn);
            return _accessToken;
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private static Uri EnsureTrailingSlash(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var address))
        {
            throw new InvalidOperationException("Payments API and Keycloak base addresses must be absolute URIs.");
        }

        return new Uri(address.AbsoluteUri.EndsWith("/", StringComparison.Ordinal)
            ? address.AbsoluteUri
            : $"{address.AbsoluteUri}/");
    }

    private sealed record KeycloakTokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("expires_in")] int ExpiresIn);

    private sealed record AccountBalanceResponse(
        string? Currency,
        PrincipalBalance Principal,
        InterestBalance Interest,
        decimal CostsRemaining,
        decimal? TotalOriginal,
        decimal? TotalPaid,
        decimal? TotalRemaining);

    private sealed record PrincipalBalance(decimal Remaining);

    private sealed record InterestBalance(decimal Remaining);
}
