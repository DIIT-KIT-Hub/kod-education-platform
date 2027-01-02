using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Cryptography;
using ODC.Gateway.Hosting;
using ODC.Gateway.Tests.Support;

namespace ODC.Gateway.Tests.Hosting;

/// <summary>
/// The gateway does not start without everything its TLS needs and the token of the bot, and never says what the token is.
/// </summary>
public sealed class StartTests : IDisposable
{
    /// <summary>
    /// The files of the gateway.
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("odc-gateway-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("--Tls:CertificatePath=")]
    [InlineData("--Tls:KeyPath=")]
    [InlineData("--Tls:ClientAuthorityPath=")]
    [InlineData("--Telegram:BotTokenPath=")]
    [InlineData("--Telegram:ConcurrentMessages=0")]
    [InlineData("--Telegram:ConcurrentMessages=many")]
    [InlineData("--Telegram:LinkHosts:0=https://odc.test/")]
    public void A_setting_that_is_missing_or_wrong_stops_the_start(string setting)
        => Assert.Throws<ValidationException>(() => Build(setting));

    [Theory]
    [InlineData("service.crt")]
    [InlineData("service.key")]
    [InlineData("ca.crt")]
    public void A_file_that_is_missing_or_broken_stops_the_start(string file)
    {
        Assert.ThrowsAny<IOException>(() => Build(null, () => File.Delete(Path.Combine(_folder, file))));
        Assert.ThrowsAny<CryptographicException>(() => Build(null, () => File.WriteAllText(Path.Combine(_folder, file), "nothing")));
    }

    [Fact]
    public void A_missing_token_stops_the_start()
        => Assert.ThrowsAny<IOException>(() => Build(null, () => File.Delete(Path.Combine(_folder, "token"))));

    [Theory]
    [InlineData("")]
    [InlineData("123456")]
    [InlineData("123456:not-a-real/../token-of-any-bot")]
    [InlineData("123456:not-a-real-token-of-any-bot 123456:not-a-real-token-of-any-bot")]
    public void A_file_that_holds_no_token_stops_the_start_and_is_not_repeated(string content)
    {
        var refusal = Assert.Throws<ValidationException>(() => Build(null, () => File.WriteAllText(Path.Combine(_folder, "token"), content)));

        Assert.Contains("Telegram:BotTokenPath", refusal.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("123456", refusal.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Builds a gateway whose settings are right but for one thing.
    /// </summary>
    /// <param name="setting">A setting that comes last and so wins.</param>
    /// <param name="spoil">Spoils a file.</param>
    private void Build(string? setting, Action? spoil = null)
    {
        using var authority = TestCertificates.Authority("ODC test authority");
        var settings = RunningService.Settings(_folder, authority);
        spoil?.Invoke();
        _ = GatewayApplication.Build(setting is null ? [.. settings] : [.. settings, setting], new IPEndPoint(IPAddress.Loopback, 0));
    }
}
