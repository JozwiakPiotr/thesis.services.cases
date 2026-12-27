using System.Net;
using System.Net.Http.Headers;
using System.Text;
using CasesApp.ApiService.Infrastructure.Keycloak;
using Microsoft.Extensions.Options;

namespace CasesApp.Tests;

public class KeycloakAdminClientTests
{
    [Test]
    public async Task GetGroupMembersUsesClientCredentialsAndReturnsStableUserIds()
    {
        var tokenRequests = 0;
        var handler = new StubHandler((request, _) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith(
                    "/protocol/openid-connect/token",
                    StringComparison.Ordinal))
            {
                tokenRequests++;
                return Task.FromResult(JsonResponse(
                    """{"access_token":"admin-token","expires_in":300}"""));
            }

            Assert.That(request.Headers.Authorization, Is.EqualTo(
                new AuthenticationHeaderValue("Bearer", "admin-token")));
            if (request.RequestUri.AbsolutePath.EndsWith("/admin/realms/cases/groups", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse(
                    """[{"id":"group-id","name":"negotiators"}]"""));
            }

            Assert.That(
                request.RequestUri.AbsolutePath,
                Is.EqualTo("/admin/realms/cases/groups/group-id/members"));
            return Task.FromResult(JsonResponse(
                """[{"id":"stable-user-id","username":"negotiator","firstName":"Nina","lastName":"Nowak","enabled":true}]"""));
        });
        using var httpClient = new HttpClient(handler);
        var client = new KeycloakAdminClient(
            httpClient,
            Options.Create(new KeycloakAdminOptions
            {
                BaseAddress = "https://keycloak.test",
                Realm = "cases",
                ClientId = "cases-api-admin",
                ClientSecret = "test-secret"
            }));

        var users = await client.GetGroupMembersAsync(
            "negotiators",
            CancellationToken.None);

        Assert.That(tokenRequests, Is.EqualTo(1));
        Assert.That(users, Has.Count.EqualTo(1));
        Assert.That(users[0].Id, Is.EqualTo("stable-user-id"));
        Assert.That(users[0].Username, Is.EqualTo("negotiator"));
        Assert.That(users[0].Enabled, Is.True);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> sendAsync)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            sendAsync(request, cancellationToken);
    }
}
