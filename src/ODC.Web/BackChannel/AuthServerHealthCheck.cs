using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;

namespace ODC.Web.BackChannel;

/// <summary>
/// The authentication server as a web process sees it (<c>/health/ready</c>): degraded while it does not answer, does not sign,
/// signs with a key this process does not know, or this process's own certificate for it ends soon. The web process still
/// serves whoever is signed in until their access token is over, so it is never unhealthy for it.
/// </summary>
/// <param name="server">The client of the server.</param>
/// <param name="keys">The keys whose tokens this process accepts.</param>
/// <param name="options">The settings of the channel.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AuthServerHealthCheck(AuthServerClient server, JwtVerificationKeys keys, IOptions<AuthServerOptions> options, TimeProvider timeProvider) : IHealthCheck
{
    /// <summary>
    /// How long before its end the certificate is told of.
    /// </summary>
    private static readonly TimeSpan CertificateNotice = TimeSpan.FromDays(30);

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        if (await server.FindHealthAsync(cancellationToken) is not { } health)
        {
            return HealthCheckResult.Degraded("The authentication server (Authentication:Server:Url) does not answer: nobody signs in and no sign-in is renewed.");
        }

        if (!health.Signs)
        {
            return HealthCheckResult.Degraded("The signing key of the authentication server makes no signature.");
        }

        if (!keys.Keys.Any(key => string.Equals(key.KeyId, health.KeyId, StringComparison.Ordinal)))
        {
            return HealthCheckResult.Degraded("The authentication server signs with a key this process does not know: add its public half to Authentication:Jwt:VerificationKeyPaths.");
        }

        return CertificateEndsSoon()
            ? HealthCheckResult.Degraded("The certificate this process shows the authentication server (Authentication:Server:CertificatePath) ends within 30 days.")
            : HealthCheckResult.Healthy();
    }

    /// <summary>
    /// Whether this process's certificate ends soon, read from its file: a replaced one counts at once.
    /// </summary>
    /// <returns>The result; also when the file cannot be read now.</returns>
    private bool CertificateEndsSoon()
    {
        try
        {
            using var certificate = X509Certificate2.CreateFromPem(File.ReadAllText(options.Value.CertificatePath));
            return new DateTimeOffset(certificate.NotAfter) - timeProvider.GetUtcNow() < CertificateNotice;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return true;
        }
    }
}
