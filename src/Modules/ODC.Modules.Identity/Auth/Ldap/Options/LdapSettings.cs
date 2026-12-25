using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;

namespace ODC.Modules.Identity.Auth.Ldap.Options;

/// <summary>
/// The rules of <see cref="LdapOptions"/> beyond the ranges: exact DNS names, certificate files that can be read, and a lock
/// shorter than its window.
/// </summary>
internal sealed class LdapSettings : IValidateOptions<LdapOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, LdapOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var failures = options.AllowedHosts
            .Where(static h => !LdapServer.IsDnsName(h))
            .Select(static h => $"Authentication:Ldap:AllowedHosts must hold exact DNS names without a scheme, a port or a wildcard: '{h}'.")
            .ToList();
        failures.AddRange(options.TrustedCertificates
            .Where(static f => !HoldsCertificates(f))
            .Select(static f => $"Authentication:Ldap:TrustedCertificates: '{f}' is no readable PEM file with a certificate."));
        if (options.AccountLockout >= options.AccountWindow)
        {
            failures.Add("Authentication:Ldap:AccountLockout must be shorter than AccountWindow: a guesser would get a fresh allowance after every lock.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    /// <summary>
    /// Whether a file holds a certificate.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The result.</returns>
    private static bool HoldsCertificates(string file)
    {
        var certificates = new X509Certificate2Collection();
        try
        {
            certificates.ImportFromPemFile(file);
            return certificates.Count > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return false;
        }
        finally
        {
            foreach (var certificate in certificates)
            {
                certificate.Dispose();
            }
        }
    }
}
