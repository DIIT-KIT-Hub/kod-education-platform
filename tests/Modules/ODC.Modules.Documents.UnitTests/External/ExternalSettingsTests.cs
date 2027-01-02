using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.External.Options;
using ODC.Platform.Infrastructure.Validation;

namespace ODC.Modules.Documents.UnitTests.External;

/// <summary>
/// A cabinet writes to strangers only from a domain its operator checked.
/// </summary>
public sealed class ExternalSettingsTests
{
    [Theory]
    [InlineData("Production", true, false, false)]
    [InlineData("Production", true, true, true)]
    [InlineData("Production", false, false, true)]
    [InlineData("Development", true, false, true)]
    public void The_sender_domain_must_be_checked_outside_development(string environment, bool enabled, bool verified, bool accepted)
    {
        IHostEnvironment host = new WebEnvironment(AppContext.BaseDirectory) { EnvironmentName = environment };

        var result = new ExternalSigningSettings(host, Options.Create(new EuropeanValidationOptions())).Validate(null, new ExternalSigningOptions { Enabled = enabled, SenderDomainVerified = verified });

        Assert.Equal(accepted, result.Succeeded);
    }

    [Theory]
    [InlineData(true, "https://validation.test:8443", true)]
    [InlineData(true, "", false)]
    [InlineData(false, "https://validation.test:8443", false)]
    public void Signers_from_the_EU_need_the_invitations_and_the_validation_service(bool enabled, string url, bool accepted)
    {
        IHostEnvironment host = new WebEnvironment(AppContext.BaseDirectory) { EnvironmentName = "Development" };
        var options = new ExternalSigningOptions { Enabled = enabled, European = new EuropeanSignersOptions { Enabled = true } };

        Assert.Equal(accepted, new ExternalSigningSettings(host, Options.Create(new EuropeanValidationOptions { Url = url })).Validate(null, options).Succeeded);
    }

    [Fact]
    public void It_is_off_until_somebody_switches_it_on()
    {
        Assert.False(new ExternalSigningOptions().Enabled);
        Assert.False(new ExternalSigningOptions().European.Enabled);
    }
}
