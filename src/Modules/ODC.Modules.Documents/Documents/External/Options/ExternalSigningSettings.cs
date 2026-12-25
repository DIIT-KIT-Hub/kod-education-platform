using Microsoft.Extensions.Options;

namespace ODC.Modules.Documents.Documents.External.Options;

/// <summary>
/// Refuses a start that would write to strangers from a domain anybody can forge: outside Development the operator says
/// that they checked its records (the command <c>email domain</c>) before the signing without an account is switched on.
/// </summary>
/// <param name="environment">The environment.</param>
internal sealed class ExternalSigningSettings(IHostEnvironment environment) : IValidateOptions<ExternalSigningOptions>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, ExternalSigningOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options is { Enabled: true, SenderDomainVerified: false } && !environment.IsDevelopment()
            ? ValidateOptionsResult.Fail("Documents:External:Enabled sends invitations to people outside the cabinet: check the SPF, DKIM and DMARC records of the sender's domain first (the command \"email domain\"), then set Documents:External:SenderDomainVerified to true.")
            : ValidateOptionsResult.Success;
    }
}
