using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// What the service's start does when it cannot go on: it runs as a process of its own, as systemd starts it, since its
/// exit code is what a service manager reads (<c>deploy/odc.service</c>: 2 is not repeated, anything else is).
/// </summary>
public sealed class StartRefusalTests : IDisposable
{
    /// <summary>
    /// A database nobody answers at: the port is closed, so the connection is refused at once.
    /// </summary>
    private const string SilentDatabase = "--ConnectionStrings:Database=Host=127.0.0.1;Port=1;Database=odc_t_refused;Username=nobody;Password=nothing;Timeout=3";

    /// <summary>
    /// The content root and the working folder of the process: no settings file, no data of the developer.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    [Theory]
    [InlineData("ConnectionStrings:Database")]
    [InlineData("Hosting:Role", "--ConnectionStrings:Database=Host=localhost;Database=odc_t_refused;Username=nobody", "--Hosting:Role=Server")]
    [InlineData("Email:SiteUrl", "--ConnectionStrings:Database=Host=localhost;Database=odc_t_refused;Username=nobody", "--Email:SiteUrl=http://localhost")]
    [InlineData("OTEL_EXPORTER_OTLP_ENDPOINT", "--ConnectionStrings:Database=Host=localhost;Database=odc_t_refused;Username=nobody", "--OTEL_EXPORTER_OTLP_ENDPOINT=http://otel-collector:4317")]
    public async Task A_start_with_wrong_settings_names_them_and_exits_2(string named, params string[] settings)
    {
        var (code, _, error) = await StartAsync(settings);

        Assert.Equal(2, code);
        Assert.Contains("The settings do not allow the server to start:", error, StringComparison.Ordinal);
        Assert.Contains(named, error, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_start_whose_database_does_not_answer_ends_as_a_failed_one_and_not_with_an_abort()
    {
        // Security test of 2026-12-28, W4A-02: the failure was thrown on, and an exception nobody handles ends the process
        // with an abort: on Linux the system then wrote the memory of the process, passwords and keys in it, to a file.
        var (code, output, error) = await StartAsync(
            SilentDatabase,
            "--Email:SiteUrl=https://odc.example.org",
            "--Seed:AdminEmail=administrator@example.org",
            "--AllowedHosts=odc.example.org");

        // Repeated by the service manager, unlike a refusal of the settings.
        Assert.Equal(1, code);
        Assert.Contains("The application failed to start", output, StringComparison.Ordinal);
        Assert.DoesNotContain("The settings do not allow the server to start:", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", error, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", output, StringComparison.Ordinal);
    }

    /// <inheritdoc />
    public void Dispose() => _folder.Dispose();

    /// <summary>
    /// Starts the host as a production server with a certificate for its key ring and the given settings, and waits for
    /// its end.
    /// </summary>
    /// <param name="settings">The settings, as arguments of the command line.</param>
    /// <returns>The exit code and what the process wrote to its two streams.</returns>
    private async Task<(int Code, string Output, string Error)> StartAsync(params string[] settings)
    {
        // An old runtime is refused before the settings, with the same exit code.
        Required.SkipWhen(
            RuntimeVersion.Judge(Environment.Version, RuntimeVersion.AspNetCoreVersion(), null, development: false).Refusal is not null,
            "The runtime of this machine is older than the start accepts.");

        // The certificate a production server cannot be built without: the settings are checked only after that.
        var password = Guid.NewGuid().ToString("N");
        var certificate = Path.Combine(_folder.Path, "data-protection.pfx");
        using (var key = RSA.Create(2048))
        {
            using var issued = new CertificateRequest("CN=ODC tests", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
            await File.WriteAllBytesAsync(certificate, issued.Export(X509ContentType.Pfx, password), TestContext.Current.CancellationToken);
        }

        var start = new ProcessStartInfo("dotnet") { WorkingDirectory = _folder.Path, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var argument in (string[])[Path.Combine(AppContext.BaseDirectory, "ODC.Web.dll"), "--environment", "Production", $"--DataProtection:CertificatePath={certificate}", $"--DataProtection:CertificatePassword={password}", .. settings])
        {
            start.ArgumentList.Add(argument);
        }

        // Neither the connection of the tests nor anything else set for the developer's own server.
        foreach (var name in start.Environment.Keys.Where(static name => name.Contains("__", StringComparison.Ordinal) || name.StartsWith("ASPNETCORE_", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(name);
        }

        using var process = Process.Start(start)!;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        limit.CancelAfter(TimeSpan.FromMinutes(2));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = await process.StandardError.ReadToEndAsync(limit.Token);
            var written = await output;
            await process.WaitForExitAsync(limit.Token);

            return (process.ExitCode, written, error);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }
}
