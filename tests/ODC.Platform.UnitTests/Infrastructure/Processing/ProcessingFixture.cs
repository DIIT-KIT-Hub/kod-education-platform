using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Processing;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Lanes;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// What the tests of the processing service's client share: the files, the encoder, certificates made in memory and a client
/// whose service is a function.
/// </summary>
internal static class ProcessingFixture
{
    /// <summary>
    /// Reads a file of tests/fixtures/processing.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <returns>The content.</returns>
    public static byte[] File(string name) => System.IO.File.ReadAllBytes(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "fixtures", "processing", name));

    /// <summary>
    /// Makes an encoder with one place in each lane.
    /// </summary>
    /// <returns>The encoder.</returns>
    public static ImageEncoder Encoder()
        => new(new WorkLane(1, 4, TimeSpan.FromSeconds(30)), new WorkLane(1, 4, TimeSpan.FromSeconds(30)));

    /// <summary>
    /// Encodes a file with the real libvips.
    /// </summary>
    /// <param name="name">The name of the file.</param>
    /// <param name="kind">What it is for.</param>
    /// <returns>The renditions.</returns>
    public static async Task<EncodedImage> EncodeAsync(string name, ImageKind kind)
    {
        using var encoder = Encoder();
        var file = File(name);
        var outcome = await encoder.EncodeAsync(new MemoryStream(file), file.Length, kind, null, TestContext.Current.CancellationToken);
        Assert.Equal(ImageVerdict.Encoded, outcome.Verdict);
        return outcome.Image!;
    }

    /// <summary>
    /// Makes a client whose service is a function.
    /// </summary>
    /// <param name="answer">The service.</param>
    /// <param name="timeoutSeconds">How long the client waits.</param>
    /// <returns>The client.</returns>
    public static ProcessingClient Client(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer, int timeoutSeconds = 30)
        => new(
            new Clients(() => new Service(answer)),
            Options.Create(new ProcessingOptions { Url = "https://processing.test:8443", TimeoutSeconds = timeoutSeconds }),
            NullLogger<ProcessingClient>.Instance);

    /// <summary>
    /// Makes a client that connects as in production.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The client.</returns>
    public static ProcessingClient Client(ProcessingOptions options)
        => new(new Clients(() => ProcessingHandler.Create(options)), Options.Create(options), NullLogger<ProcessingClient>.Instance);

    /// <summary>
    /// Makes the image processor over a client.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>The processor.</returns>
    public static RemoteImageProcessor Processor(ProcessingClient client) => new(client, NullLogger<RemoteImageProcessor>.Instance);

    /// <summary>
    /// Makes an authority.
    /// </summary>
    /// <param name="name">Its name.</param>
    /// <returns>The certificate with its key.</returns>
    public static X509Certificate2 Authority(string name)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>
    /// Issues a certificate and writes it with its key into two PEM files.
    /// </summary>
    /// <param name="folder">The folder of the files.</param>
    /// <param name="authority">Who issues it.</param>
    /// <param name="name">Its common name and the name of the files; the server's DNS name too.</param>
    /// <param name="usage">What it is for.</param>
    /// <returns>The paths.</returns>
    public static (string Certificate, string Key) Issue(string folder, X509Certificate2 authority, string name, string usage)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest($"CN={name}", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: false, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid(usage)], critical: false));
        var names = new SubjectAlternativeNameBuilder();
        names.AddDnsName(name);
        request.CertificateExtensions.Add(names.Build());
        using var certificate = request.Create(authority, DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddDays(7), RandomNumberGenerator.GetBytes(16));
        var paths = (Path.Combine(folder, $"{name}.crt"), Path.Combine(folder, $"{name}.key"));
        System.IO.File.WriteAllText(paths.Item1, certificate.ExportCertificatePem());
        System.IO.File.WriteAllText(paths.Item2, key.ExportPkcs8PrivateKeyPem());
        return paths;
    }

    /// <summary>
    /// Writes an authority's certificate, without its key.
    /// </summary>
    /// <param name="folder">The folder of the file.</param>
    /// <param name="authority">The authority.</param>
    /// <returns>The path.</returns>
    public static string Write(string folder, X509Certificate2 authority)
    {
        var path = Path.Combine(folder, $"{Guid.NewGuid():N}.crt");
        System.IO.File.WriteAllText(path, authority.ExportCertificatePem());
        return path;
    }

    /// <summary>
    /// Makes an HTTP client of a new handler each time.
    /// </summary>
    /// <param name="handler">Makes the handler.</param>
    private sealed class Clients(Func<HttpMessageHandler> handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler()) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>
    /// A service that is a function; it reads the body first, as a server does.
    /// </summary>
    /// <param name="answer">The service.</param>
    private sealed class Service(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is { } content)
            {
                await content.LoadIntoBufferAsync(cancellationToken);
            }

            return await answer(request, cancellationToken);
        }
    }
}
