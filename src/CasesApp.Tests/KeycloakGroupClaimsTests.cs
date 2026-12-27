using System.Security.Claims;
using CasesApp.ApiService.Infrastructure.Keycloak;

namespace CasesApp.Tests;

public class KeycloakGroupClaimsTests
{
    [TestCase("/managers", "managers")]
    [TestCase("negotiators", "negotiators")]
    [TestCase("/department/managers", "managers")]
    public void IsMemberOfRecognizesKeycloakGroupPaths(string groupClaim, string expectedGroup)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("groups", groupClaim)],
            "test"));

        Assert.That(KeycloakGroupClaims.IsMemberOf(user, expectedGroup), Is.True);
    }

    [Test]
    public void IsMemberOfDoesNotMatchPartialGroupNames()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("groups", "/assistant-managers")],
            "test"));

        Assert.That(KeycloakGroupClaims.IsMemberOf(user, "managers"), Is.False);
    }

    [Test]
    public void GetUserIdPrefersKeycloakSubject()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim("sub", "keycloak-user-id"),
                new Claim(ClaimTypes.NameIdentifier, "mapped-id")
            ],
            "test"));

        Assert.That(KeycloakGroupClaims.GetUserId(user), Is.EqualTo("keycloak-user-id"));
    }
}
