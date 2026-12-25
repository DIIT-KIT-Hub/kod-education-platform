using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Broker;

namespace ODC.Web.Hosting;

/// <summary>
/// The check of the broker's settings at the start (section <c>Broker</c>): an account with a password in every role, a
/// readable certificate of the authority, and outside Development TLS to a broker on another machine — its password and
/// the identifiers of the documents' events would travel in the clear (like <c>DatabaseTransport</c> for PostgreSQL). A
/// refusal never repeats the password.
/// </summary>
/// <param name="environment">The host environment.</param>
internal sealed class BrokerSettings(IHostEnvironment environment) : IValidateOptions<BrokerOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, BrokerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.IsConfigured)
        {
            return ValidateOptionsResult.Success;
        }

        if (Uri.CheckHostName(options.Host) == UriHostNameType.Unknown)
        {
            return ValidateOptionsResult.Fail("Broker:Host must be a host name or an address alone; the port goes into Broker:Port.");
        }

        if (string.IsNullOrWhiteSpace(options.UserName) || string.IsNullOrEmpty(options.Password))
        {
            return ValidateOptionsResult.Fail("Broker:Host needs Broker:UserName and Broker:Password (the password as a secret): the broker lets nobody in without an account.");
        }

        if (!options.UseTls)
        {
            return environment.IsDevelopment() || SettingsValidation.IsLocal(options.Host)
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail("Broker:UseTls=false sends the broker's password in the clear to another machine: turn it on.");
        }

        if (string.IsNullOrWhiteSpace(options.CertificateAuthorityPath))
        {
            return ValidateOptionsResult.Success;
        }

        try
        {
            _ = options.ReadAuthority();
            return ValidateOptionsResult.Success;
        }
        catch (Exception exception) when (exception is CryptographicException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return ValidateOptionsResult.Fail($"Broker:CertificateAuthorityPath cannot be read as PEM certificates ({exception.GetType().Name}).");
        }
    }
}
