using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Ldap.Options;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// Where the cabinet may connect: exact names of the operator's list, TLS alone, a readable list of authorities.
/// </summary>
public sealed class LdapSettingsTests
{
    [Fact]
    public void Nothing_is_allowed_until_the_operator_names_a_host()
    {
        var options = new LdapOptions();

        Assert.True(Check(options).Succeeded);
        Assert.False(options.IsAllowedHost("dc1.company.example"));
        options.AllowedHosts = ["dc1.company.example"];
        Assert.True(Check(options).Succeeded);
        Assert.True(options.IsAllowedHost("DC1.company.example"));
        Assert.False(options.IsAllowedHost("sub.dc1.company.example"));
        Assert.False(options.IsAllowedHost("company.example"));
    }

    [Theory]
    [InlineData("*.company.example")]
    [InlineData("ldaps://dc1.company.example")]
    [InlineData("dc1.company.example:636")]
    [InlineData("dc1")]
    [InlineData("10.0.0.5")]
    [InlineData("dc1..example")]
    [InlineData("")]
    public void A_host_is_an_exact_name(string host)
    {
        var result = Check(new LdapOptions { AllowedHosts = [host] });

        Assert.True(result.Failed);
        Assert.Contains("AllowedHosts", result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_list_of_authorities_stops_the_start()
    {
        using var folder = new TemporaryFolder();
        var empty = Path.Combine(folder.Path, "empty.pem");
        File.WriteAllText(empty, "no certificate");

        Assert.True(Check(new LdapOptions { TrustedCertificates = [Path.Combine(folder.Path, "missing.pem")] }).Failed);
        Assert.True(Check(new LdapOptions { TrustedCertificates = [empty] }).Failed);
    }

    [Fact]
    public void A_lock_ends_before_the_failures_are_forgotten()
        => Assert.True(Check(new LdapOptions { AccountLockout = TimeSpan.FromHours(1), AccountWindow = TimeSpan.FromHours(1) }).Failed);

    [Theory]
    [InlineData("ldaps://DC1.company.example", "ldaps://dc1.company.example", 636)]
    [InlineData(" ldap://dc1.company.example ", "ldap://dc1.company.example", 389)]
    public void An_address_names_the_host_and_how_TLS_begins(string typed, string kept, int port)
    {
        var server = LdapServer.Find(typed);

        Assert.NotNull(server);
        Assert.Equal(kept, server.Address);
        Assert.Equal(port, server.Port);
        Assert.Equal(port == 389, server.UsesStartTls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("dc1.company.example")]
    [InlineData("https://dc1.company.example")]
    [InlineData("ldaps://dc1.company.example:1636")]
    [InlineData("ldaps://dc1.company.example/DC=company")]
    [InlineData("ldaps://user@dc1.company.example")]
    [InlineData("ldaps://127.0.0.1")]
    [InlineData("ldaps://localhost")]
    [InlineData("ldaps://")]
    [InlineData("ldaps://-dc1.company.example")]
    [InlineData("ldaps://dc1-.company.example")]
    [InlineData("ldaps://dc_1.company.example")]
    [InlineData("ldaps://a23456789-123456789-123456789-123456789-123456789-123456789-1234.example")]
    public void Anything_else_is_no_address(string? typed) => Assert.Null(LdapServer.Find(typed));

    /// <summary>
    /// Checks the settings as the start does.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The result.</returns>
    private static ValidateOptionsResult Check(LdapOptions options) => new LdapSettings().Validate(null, options);
}
