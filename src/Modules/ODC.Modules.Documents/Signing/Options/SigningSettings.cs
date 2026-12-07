using Microsoft.Extensions.Options;

namespace ODC.Modules.Documents.Signing.Options;

/// <summary>
/// The signing settings that are for a developer's machine only: outside Development the revocation of signers'
/// certificates is checked and no CA is trusted besides the trust list (review R7-N03).
/// </summary>
/// <param name="environment">The host environment.</param>
internal sealed class SigningSettings(IHostEnvironment environment) : IValidateOptions<SigningOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, SigningOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (environment.IsDevelopment())
        {
            return ValidateOptionsResult.Success;
        }

        if (!options.CheckRevocation)
        {
            return ValidateOptionsResult.Fail("Signing:CheckRevocation is off: outside Development a revoked certificate would sign documents.");
        }

        return options.AdditionalTrustAnchors.Any(static path => !string.IsNullOrWhiteSpace(path))
            ? ValidateOptionsResult.Fail("Signing:AdditionalTrustAnchors is set: outside Development only the CAs of the trust list sign qualified certificates.")
            : ValidateOptionsResult.Success;
    }
}
