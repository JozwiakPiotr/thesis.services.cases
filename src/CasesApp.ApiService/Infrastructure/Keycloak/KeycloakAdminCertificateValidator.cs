using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

public static class KeycloakAdminCertificateValidator
{
    private static readonly Oid ServerAuthenticationOid = new("1.3.6.1.5.5.7.3.1");

    public static bool IsValid(
        X509Certificate2? certificate,
        X509Chain? presentedChain,
        SslPolicyErrors errors,
        X509Certificate2 trustedRoot)
    {
        if (certificate is null
            || (errors & (SslPolicyErrors.RemoteCertificateNameMismatch
                | SslPolicyErrors.RemoteCertificateNotAvailable)) != 0)
        {
            return false;
        }

        using var validationChain = new X509Chain();
        var policy = validationChain.ChainPolicy;
        policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
        policy.CustomTrustStore.Add(trustedRoot);
        policy.ApplicationPolicy.Add(ServerAuthenticationOid);
        policy.RevocationMode = X509RevocationMode.NoCheck;

        if (presentedChain is not null)
        {
            for (var index = 1; index < presentedChain.ChainElements.Count; index++)
            {
                policy.ExtraStore.Add(presentedChain.ChainElements[index].Certificate);
            }
        }

        return validationChain.Build(certificate);
    }
}
