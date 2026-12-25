using Microsoft.Extensions.Hosting;
using ODC.Modules.Documents.Documents.External.Options;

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

        var result = new ExternalSigningSettings(host).Validate(null, new ExternalSigningOptions { Enabled = enabled, SenderDomainVerified = verified });

        Assert.Equal(accepted, result.Succeeded);
    }

    [Fact]
    public void It_is_off_until_somebody_switches_it_on() => Assert.False(new ExternalSigningOptions().Enabled);
}
