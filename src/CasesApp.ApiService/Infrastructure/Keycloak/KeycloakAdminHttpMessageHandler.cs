using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace CasesApp.ApiService.Infrastructure.Keycloak;

internal sealed class KeycloakAdminHttpMessageHandler : HttpClientHandler
{
    private readonly X509Certificate2 trustedRoot;

    public KeycloakAdminHttpMessageHandler(string caCertificatePath)
    {
        trustedRoot = X509Certificate2.CreateFromPem(File.ReadAllText(caCertificatePath));
        ServerCertificateCustomValidationCallback = ValidateServerCertificate;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            trustedRoot.Dispose();
        }

        base.Dispose(disposing);
    }

    private bool ValidateServerCertificate(
        HttpRequestMessage request,
        X509Certificate2? certificate,
        X509Chain? chain,
        SslPolicyErrors errors) =>
        KeycloakAdminCertificateValidator.IsValid(
            certificate,
            chain,
            errors,
            trustedRoot);
}
