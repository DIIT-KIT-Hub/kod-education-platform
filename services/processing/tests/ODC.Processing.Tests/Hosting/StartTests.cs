using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Cryptography;
using ODC.Processing.Hosting;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Hosting;

/// <summary>
/// The service does not start without everything its TLS needs.
/// </summary>
public sealed class StartTests : IDisposable
{
    /// <summary>
    /// The files of the certificates.
    /// </summary>
    private readonly string _folder = Directory.CreateTempSubdirectory("odc-processing-").FullName;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData("--Tls:CertificatePath=")]
    [InlineData("--Tls:KeyPath=")]
    [InlineData("--Tls:ClientAuthorityPath=")]
    [InlineData("--Images:Concurrent=0")]
    [InlineData("--Conversion:TimeoutSeconds=many")]
    [InlineData("--Workbooks:Waiting=65")]
    [InlineData("--Recognition:MaxPages=0")]
    [InlineData("--Recognition:Languages=ukr --user-words")]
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
    public void A_certificate_that_is_no_authority_is_not_taken_for_one()
        => Assert.ThrowsAny<CryptographicException>(() => Build(null, () => File.Copy(Path.Combine(_folder, "service.crt"), Path.Combine(_folder, "ca.crt"), overwrite: true)));

    /// <summary>
    /// Builds a service whose settings are right but for one thing.
    /// </summary>
    /// <param name="setting">A setting that comes last and so wins.</param>
    /// <param name="spoil">Spoils a file.</param>
    private void Build(string? setting, Action? spoil = null)
    {
        using var authority = TestCertificates.Authority("ODC test authority");
        var settings = RunningService.Settings(_folder, authority);
        spoil?.Invoke();
        _ = ProcessingApplication.Build(setting is null ? [.. settings] : [.. settings, setting], new IPEndPoint(IPAddress.Loopback, 0));
    }
}
