using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.Documents.External.Options;

/// <summary>
/// Refuses a start that would write to strangers from a domain anybody can forge: outside Development the operator says
/// that they checked its records (the command <c>email domain</c>) before the signing without an account is switched on. And
/// one that would invite people with a certificate issued in the EU without what judges such certificates.
/// </summary>
/// <param name="environment">The environment.</param>
/// <param name="validation">The settings of the European validation service, which signers with a certificate issued in the EU need.</param>
internal sealed class ExternalSigningSettings(IHostEnvironment environment, IOptions<EuropeanValidationOptions> validation) : IValidateOptions<ExternalSigningOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ExternalSigningOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.European.Enabled && !options.Enabled)
        {
            return ValidateOptionsResult.Fail("Documents:External:European:Enabled invites people without an account: turn Documents:External:Enabled on too.");
        }

        if (options.European.Enabled && !validation.Value.IsConfigured)
        {
            return ValidateOptionsResult.Fail("Documents:External:European:Enabled takes signatures whose certificates only the European validation service can judge: set Validation:Url (services/validation) too.");
        }

        return options is { Enabled: true, SenderDomainVerified: false } && !environment.IsDevelopment()
            ? ValidateOptionsResult.Fail("Documents:External:Enabled sends invitations to people outside the cabinet: check the SPF, DKIM and DMARC records of the sender's domain first (the command \"email domain\"), then set Documents:External:SenderDomainVerified to true.")
            : ValidateOptionsResult.Success;
    }
}
