using System.Globalization;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace ODC.Modules.Identity.Auth.Saml.Services;

/// <summary>
/// The certificates of the SAML providers (<c>/health/ready</c>): degraded from <see cref="SamlCertificateWatch.Ahead"/> before
/// the last pinned certificate of a provider in use ends, and after it. It reads the master, so it stands in every process.
/// </summary>
/// <param name="watch">Finds the providers.</param>
internal sealed class SamlCertificateHealthCheck(SamlCertificateWatch watch) : IHealthCheck
{
    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var ending = await watch.FindAsync(cancellationToken);
        if (ending.Count == 0)
        {
            return HealthCheckResult.Healthy();
        }

        var first = ending[0];
        return HealthCheckResult.Degraded(string.Create(
            CultureInfo.InvariantCulture,
            $"The last SAML certificate of {ending.Count} sign-in provider(s) ends within {SamlCertificateWatch.Ahead.Days} days or has ended; the first is that of {first.Provider}, {first.EndsAt.UtcDateTime:yyyy-MM-dd} UTC. Nobody signs in through a provider after that day: add its new certificate on /admin/sign-in-providers."));
    }
}
