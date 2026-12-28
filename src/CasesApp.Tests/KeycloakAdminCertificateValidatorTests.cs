using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using CasesApp.ApiService.Infrastructure.Keycloak;

namespace CasesApp.Tests;

public class KeycloakAdminCertificateValidatorTests
{
    [Test]
    public void HttpHandlerLoadsCertificateOnlyPemFile()
    {
        using var root = CreateRootCertificate();
        var caCertificatePath = Path.GetTempFileName();

        try
        {
            File.WriteAllText(caCertificatePath, root.ExportCertificatePem());

            using var handler = new KeycloakAdminHttpMessageHandler(caCertificatePath);
        }
        finally
        {
            File.Delete(caCertificatePath);
        }
    }

    [Test]
    public void IsValidAcceptsAHostCertificateSignedByTheConfiguredRoot()
    {
        using var root = CreateRootCertificate();
        using var server = CreateServerCertificate(root);

        var isValid = KeycloakAdminCertificateValidator.IsValid(
            server,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            root);

        Assert.That(isValid, Is.True);
    }

    [Test]
    public void IsValidRejectsAHostNameMismatch()
    {
        using var root = CreateRootCertificate();
        using var server = CreateServerCertificate(root);

        var isValid = KeycloakAdminCertificateValidator.IsValid(
            server,
            null,
            SslPolicyErrors.RemoteCertificateNameMismatch,
            root);

        Assert.That(isValid, Is.False);
    }

    [Test]
    public void IsValidRejectsCertificatesFromAnUntrustedRoot()
    {
        using var issuingRoot = CreateRootCertificate();
        using var trustedRoot = CreateRootCertificate();
        using var server = CreateServerCertificate(issuingRoot);

        var isValid = KeycloakAdminCertificateValidator.IsValid(
            server,
            null,
            SslPolicyErrors.RemoteCertificateChainErrors,
            trustedRoot);

        Assert.That(isValid, Is.False);
    }

    private static X509Certificate2 CreateRootCertificate()
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=Test Root CA",
            key,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(
                X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign,
                true));

        return request.CreateSelfSigned(
            DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 CreateServerCertificate(X509Certificate2 root)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=keycloak.test",
            key,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(
            new X509BasicConstraintsExtension(false, false, 0, true));
        request.CertificateExtensions.Add(
            new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));

        var subjectAlternativeName = new SubjectAlternativeNameBuilder();
        subjectAlternativeName.AddDnsName("keycloak.test");
        request.CertificateExtensions.Add(subjectAlternativeName.Build());

        var extendedKeyUsage = new OidCollection
        {
            new("1.3.6.1.5.5.7.3.1")
        };
        request.CertificateExtensions.Add(
            new X509EnhancedKeyUsageExtension(extendedKeyUsage, true));

        return request.Create(
            root,
            DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddDays(7),
            [1, 2, 3]);
    }
}
