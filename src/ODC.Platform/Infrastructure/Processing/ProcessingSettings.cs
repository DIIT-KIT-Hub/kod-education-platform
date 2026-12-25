using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using ODC.Processing.Core.Security;

namespace ODC.Platform.Infrastructure.Processing;

/// <summary>
/// The check of the service's settings at the start, in every environment: an https address and the three files of the
/// mutual TLS, which can be read. There is no way to call the service without them.
/// </summary>
internal sealed class ProcessingSettings : IValidateOptions<ProcessingOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ProcessingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.IsConfigured)
        {
            return ValidateOptionsResult.Success;
        }

        if (!Uri.TryCreate(options.Url, UriKind.Absolute, out var address) || address.Scheme != Uri.UriSchemeHttps
            || address.PathAndQuery != "/" || address.Fragment.Length > 0 || address.UserInfo.Length > 0)
        {
            return ValidateOptionsResult.Fail("Processing:Url must be the https address of the processing service without a path, for example https://processing:8443.");
        }

        if (string.IsNullOrWhiteSpace(options.ClientCertificatePath) || string.IsNullOrWhiteSpace(options.ClientCertificateKeyPath) || string.IsNullOrWhiteSpace(options.CertificateAuthorityPath))
        {
            return ValidateOptionsResult.Fail("Processing:Url needs Processing:ClientCertificatePath, Processing:ClientCertificateKeyPath and Processing:CertificateAuthorityPath: the service answers nobody without a certificate.");
        }

        try
        {
            using var certificate = PemCertificates.LoadWithKey(options.ClientCertificatePath, options.ClientCertificateKeyPath);
            using var authority = PinnedAuthority.Load(options.CertificateAuthorityPath);
            return ValidateOptionsResult.Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or CryptographicException or ArgumentException)
        {
            return ValidateOptionsResult.Fail($"The certificates of the section Processing cannot be read ({exception.GetType().Name}).");
        }
    }
}
