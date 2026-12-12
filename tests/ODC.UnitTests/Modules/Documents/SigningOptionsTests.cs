using ODC.Modules.Documents.Signing.Options;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The ports the signing relay contacts: the operator's list as a whole, the defaults when it names none.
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
}
