using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting.Internal;
using ODC.Platform.Infrastructure.Broker;
using ODC.Platform.Infrastructure.Outbox;
using ODC.Web.Hosting;

namespace ODC.Web.UnitTests.Hosting;

/// <summary>
/// The settings of the broker and of the outbox a process refuses to start with, and the broker's certificate. No test
/// talks to a real broker.
/// </summary>
public sealed class BrokerSettingsTests
{
    /// <summary>
    /// A password no message may repeat.
    /// </summary>
    private const string Secret = "do-not-repeat-me";

    [Theory]
    [InlineData("Production", "", false, true)]
    [InlineData("Production", "localhost", false, true)]
    [InlineData("Production", "127.0.0.1", false, true)]
    [InlineData("Production", "broker.example.gov.ua", true, true)]
    [InlineData("Production", "broker.example.gov.ua", false, false)]
    [InlineData("Production", "10.0.0.5", false, false)]
    [InlineData("Production", "amqps://broker.example.gov.ua", true, false)]
    [InlineData("Development", "broker.example.gov.ua", false, true)]
    public void A_broker_on_another_machine_needs_tls_outside_development(string environment, string host, bool tls, bool valid)
    {
        var result = Settings(environment).Validate(null, new BrokerOptions { Host = host, UseTls = tls, UserName = "odc_web", Password = Secret });

        Assert.Equal(valid, result.Succeeded);
        Assert.DoesNotContain(Secret, result.FailureMessage ?? string.Empty, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", Secret)]
    [InlineData("odc_web", "")]
    public void A_configured_broker_needs_an_account(string user, string password)
    {
        var result = Settings("Development").Validate(null, new BrokerOptions { Host = "localhost", UserName = user, Password = password });

        Assert.True(result.Failed);
        Assert.DoesNotContain(Secret, result.FailureMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void The_file_of_the_authority_must_hold_certificates()
    {
        var path = Path.GetTempFileName();
        try
        {
            var options = new BrokerOptions { Host = "broker.example.gov.ua", UserName = "odc_web", Password = Secret, CertificateAuthorityPath = path };
            Assert.True(Settings("Production").Validate(null, options).Failed);

            using var authority = Authority("CN=Tests");
            File.WriteAllText(path, authority.ExportCertificatePem());
            Assert.True(Settings("Production").Validate(null, options).Succeeded);

            options.CertificateAuthorityPath = path + ".missing";
            Assert.True(Settings("Production").Validate(null, options).Failed);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(OutboxDeliveryMode.Inline, null, true)]
    [InlineData(OutboxDeliveryMode.Broker, null, false)]
    [InlineData(OutboxDeliveryMode.Broker, "localhost", true)]
    [InlineData((OutboxDeliveryMode)7, "localhost", false)]
    public void The_workers_deliver_only_with_a_broker(OutboxDeliveryMode delivery, string? host, bool valid)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [BrokerOptions.HostKey] = host }).Build();

        Assert.Equal(valid, new OutboxSettings(configuration).Validate(null, new OutboxOptions { Delivery = delivery }).Succeeded);
    }

    [Fact]
    public void Without_settings_there_is_no_broker_and_a_request_delivers_itself()
    {
        Assert.False(new BrokerOptions().IsConfigured);
        Assert.True(new BrokerOptions().UseTls);
        Assert.Equal(OutboxDeliveryMode.Inline, new OutboxOptions().Delivery);
    }

    [Fact]
    public void The_broker_proves_its_name_with_a_certificate_of_the_authority()
    {
        using var authority = Authority("CN=Tests");
        using var stranger = Authority("CN=Stranger");
        using var server = Server(authority);
        X509Certificate2Collection trusted = [authority];

        Assert.True(BrokerConnections.IsTrusted(trusted, server, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(BrokerConnections.IsTrusted([stranger], server, null, SslPolicyErrors.RemoteCertificateChainErrors));
        Assert.False(BrokerConnections.IsTrusted(trusted, server, null, SslPolicyErrors.RemoteCertificateNameMismatch));
        Assert.False(BrokerConnections.IsTrusted(trusted, null, null, SslPolicyErrors.RemoteCertificateNotAvailable));
    }

    /// <summary>
    /// The check in an environment.
    /// </summary>
    /// <param name="environment">The environment name.</param>
    /// <returns>The check.</returns>
    private static BrokerSettings Settings(string environment) => new(new HostingEnvironment { EnvironmentName = environment });

    /// <summary>
    /// Makes an authority.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The certificate with its key.</returns>
    private static X509Certificate2 Authority(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>
    /// Makes a server's certificate.
    /// </summary>
    /// <param name="authority">Its authority.</param>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 Server(X509Certificate2 authority)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=broker.example.gov.ua", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        return request.Create(authority, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(1), [1, 2, 3, 4]);
    }
}
