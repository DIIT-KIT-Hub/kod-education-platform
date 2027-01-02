using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Validation;
using ODC.Platform.Modules;
using ODC.Platform.UnitTests.Infrastructure.Processing;
using ODC.Processing.Core.Security;

namespace ODC.Platform.UnitTests.Infrastructure.Validation;

/// <summary>
/// The settings of the European validation service: an https address with the three files of the mutual TLS, or nothing at all.
/// </summary>
public sealed class EuropeanValidationSettingsTests : IDisposable
{
    /// <summary>
    /// The files of the certificates.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The authority the cabinet is given.
    /// </summary>
    private readonly X509Certificate2 _authority = ProcessingFixture.Authority("ODC test authority");

    /// <inheritdoc />
    public void Dispose()
    {
        _authority.Dispose();
        _folder.Dispose();
    }

    [Fact]
    public void The_start_refuses_an_address_without_TLS_or_without_the_files()
    {
        var (certificate, key) = ProcessingFixture.Issue(_folder.Path, _authority, "odc-web", PinnedAuthority.ClientUsage);
        var authority = ProcessingFixture.Write(_folder.Path, _authority);
        var settings = new EuropeanValidationSettings();

        Assert.True(settings.Validate(null, new EuropeanValidationOptions()).Succeeded);
        Assert.True(settings.Validate(null, With("https://validation:8443", certificate, authority)).Succeeded);
        Assert.True(settings.Validate(null, With("http://validation:8443", certificate, authority)).Failed);
        Assert.True(settings.Validate(null, With("https://validation:8443/v1", certificate, authority)).Failed);
        Assert.True(settings.Validate(null, With("https://user@validation:8443", certificate, authority)).Failed);
        Assert.True(settings.Validate(null, With("https://validation:8443", string.Empty, authority)).Failed);
        Assert.True(settings.Validate(null, With("https://validation:8443", Path.Combine(_folder.Path, "missing.crt"), authority)).Failed);

        // A certificate that is no authority's cannot be pinned as one.
        Assert.True(settings.Validate(null, With("https://validation:8443", certificate, certificate)).Failed);

        EuropeanValidationOptions With(string url, string path, string pinned)
            => new() { Url = url, ClientCertificatePath = path, ClientCertificateKeyPath = key, CertificateAuthorityPath = pinned };
    }

    [Theory]
    [InlineData("https://validation:8443", true)]
    [InlineData("", false)]
    public void The_readiness_asks_the_service_only_where_there_is_one(string url, bool isAsked)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new("Validation:Url", url)]).Build();
        var services = new ServiceCollection();
        services.AddEuropeanValidation(configuration);

        using var provider = services.BuildServiceProvider();
        var checks = provider.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations;
        Assert.Equal(isAsked, checks.Any(static c => c.Name == "validation" && c.Tags.Contains(HealthCheckTags.Ready)));
    }
}
