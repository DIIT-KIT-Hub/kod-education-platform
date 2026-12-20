using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// A passkey belongs to the host of the cabinet's public address and answers only pages of exactly that origin.
/// </summary>
public sealed class PasskeySettingsTests
{
    [Theory]
    [InlineData("https://odc.example.com/", "https://odc.example.com", true)]
    [InlineData("https://odc.example.com:443", "https://odc.example.com", true)]
    [InlineData("https://localhost:7180", "https://localhost:7180", true)]
    [InlineData("https://odc.example.com", "http://odc.example.com", false)]
    [InlineData("https://odc.example.com", "https://odc.example.com:8443", false)]
    [InlineData("https://odc.example.com", "https://www.odc.example.com", false)]
    [InlineData("https://odc.example.com", "https://odc.example.com.evil.test", false)]
    [InlineData("https://odc.example.com", "null", false)]
    public async Task Only_the_cabinets_own_origin_is_accepted(string site, string origin, bool accepted)
    {
        var options = Configure(site);

        Assert.Equal(new Uri(site).IdnHost, options.ServerDomain);
        Assert.Equal(accepted, await options.ValidateOrigin!(Context(origin, crossOrigin: false)));
        Assert.False(await options.ValidateOrigin(Context(origin, crossOrigin: true)));
    }

    [Fact]
    public async Task A_host_of_another_script_is_compared_in_the_ascii_form_browsers_write()
    {
        // пошта.укр, as EmailAddress knows it too.
        var options = Configure("https://пошта.укр");

        Assert.Equal("xn--80a1acn3a.xn--j1amh", options.ServerDomain);
        Assert.True(await options.ValidateOrigin!(Context("https://xn--80a1acn3a.xn--j1amh", crossOrigin: false)));
    }

    [Fact]
    public void The_device_must_verify_the_person_and_store_the_account()
    {
        var options = Configure("https://odc.example.com");

        Assert.Equal("required", options.UserVerificationRequirement);
        Assert.Equal("required", options.ResidentKeyRequirement);
        Assert.Equal("none", options.AttestationConveyancePreference);
    }

    /// <summary>
    /// Configures the options for a public address.
    /// </summary>
    /// <param name="site">The address.</param>
    /// <returns>The options.</returns>
    private static IdentityPasskeyOptions Configure(string site)
    {
        var options = new IdentityPasskeyOptions();
        new PasskeySettings(Options.Create(new EmailOptions { SiteUrl = site })).Configure(options);
        return options;
    }

    /// <summary>
    /// A page that asks.
    /// </summary>
    /// <param name="origin">Its origin.</param>
    /// <param name="crossOrigin">Whether it is a frame of another site.</param>
    /// <returns>The context.</returns>
    private static PasskeyOriginValidationContext Context(string origin, bool crossOrigin)
        => new() { HttpContext = new DefaultHttpContext(), Origin = origin, CrossOrigin = crossOrigin, TopOrigin = null };
}
