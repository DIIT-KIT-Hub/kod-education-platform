using Microsoft.Extensions.Configuration;
using ODC.Modules.Documents.Signing.Options;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The ports the signing relay contacts: the operator's list as a whole, the defaults when it names none; the hosts: the
/// known servers of the providers and the operator's own added to them.
/// </summary>
public sealed class SigningOptionsTests
{
    [Theory]
    [InlineData(80)]
    [InlineData(443)]
    [InlineData(8080)]
    [InlineData(43221)]
    [InlineData(43222)]
    public void Without_a_list_the_providers_usual_ports_are_allowed(int port)
        => Assert.True(new SigningOptions().IsAllowedPort(port));

    [Theory]
    [InlineData(22)]
    [InlineData(5432)]
    [InlineData(8443)]
    public void Without_a_list_no_other_port_is_allowed(int port)
        => Assert.False(new SigningOptions().IsAllowedPort(port));

    [Fact]
    public void A_list_is_the_only_ports_allowed()
    {
        var options = new SigningOptions { AllowedPorts = [443] };

        Assert.True(options.IsAllowedPort(443));
        Assert.False(options.IsAllowedPort(80));
        Assert.False(options.IsAllowedPort(43221));
    }

    [Fact]
    public void A_host_of_an_override_file_is_added_to_the_known_servers_never_put_in_the_place_of_one()
    {
        // Review R7-W08: appsettings.json listed the known servers under Signing:AllowedHosts, and a list in an override
        // file (appsettings.Production.json, Signing__AllowedHosts__0) replaced them one by one by index. The known
        // servers are the code's now, and appsettings.json names no list the operator's could be merged with.
        var settings = Path.Combine(ServerAssemblies.RepositoryRoot(), "src", "ODC.Web", "appsettings.json");
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(settings, optional: false, reloadOnChange: false)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Signing:AllowedHosts:0"] = "ocsp.own-provider.example.ua" })
            .Build();
        var options = configuration.GetSection(SigningOptions.SectionName).Get<SigningOptions>()!;

        Assert.Equal(["ocsp.own-provider.example.ua"], options.AllowedHosts);
        Assert.True(options.IsAllowedHost("ocsp.own-provider.example.ua"));
        Assert.True(options.IsAllowedHost(SigningOptions.KnownHosts[0]));
        Assert.All(SigningOptions.KnownHosts, host => Assert.True(options.IsAllowedHost(host.ToUpperInvariant())));
        Assert.False(options.IsAllowedHost("internal.example.ua"));
        Assert.Empty(new ConfigurationBuilder().AddJsonFile(settings, optional: false, reloadOnChange: false).Build().GetSection("Signing:AllowedHosts").GetChildren());
    }
}
