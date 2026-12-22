using System.Security.Cryptography.X509Certificates;

namespace DayByDay.Api.Host.Configuration;

// The HTTPS certificate and its private key as PEM text in ENV_TLS_CERT and ENV_TLS_KEY. The certificate is built in
// memory, so no key file is written or mounted. Without both variables Kestrel serves no HTTPS certificate of its own,
// and an HTTPS address then fails at start, which is the intended refusal.
internal static class TlsCertificate
{
    public static X509Certificate2? FromEnvironment() =>
        Create(
            Environment.GetEnvironmentVariable("ENV_TLS_CERT"),
            Environment.GetEnvironmentVariable("ENV_TLS_KEY")
        );

    public static X509Certificate2? Create(string? certificate, string? key)
    {
        if (string.IsNullOrWhiteSpace(certificate) && string.IsNullOrWhiteSpace(key))
        {
            return null;
        }
        if (string.IsNullOrWhiteSpace(certificate) || string.IsNullOrWhiteSpace(key))
        {
            throw new InvalidOperationException("Set both ENV_TLS_CERT and ENV_TLS_KEY.");
        }
        // The environment may carry the PEM with escaped line breaks.
        using var pem = X509Certificate2.CreateFromPem(Unescape(certificate), Unescape(key));
        // An ephemeral key is not accepted by every platform's TLS stack. The PKCS #12 round trip makes it usable.
        return X509CertificateLoader.LoadPkcs12(pem.Export(X509ContentType.Pkcs12), null);
    }

    private static string Unescape(string value) => value.Replace("\\n", "\n").Trim();
}
