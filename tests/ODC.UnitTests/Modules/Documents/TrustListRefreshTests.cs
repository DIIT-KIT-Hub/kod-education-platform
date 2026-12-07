using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Signatures;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The trust list the signing pages and the server's check use: the store reads the downloaded copy first and the
/// bundled one otherwise, keeps a replaced list on disk, and the refresh replaces it only with a valid, changed list
/// downloaded over HTTPS within its size.
/// </summary>
public sealed class TrustListRefreshTests : IDisposable
{
    /// <summary>
    /// The content root (the cache folder) and the web root (the bundled copy).
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The settings of the signing.
    /// </summary>
    private readonly SigningOptions _options = new() { TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.FromHours(1) } };

    /// <summary>
    /// Initializes a new instance of the <see cref="TrustListRefreshTests"/> class with the bundled copy in the web root.
    /// </summary>
    public TrustListRefreshTests()
    {
        var bundled = Directory.CreateDirectory(Path.Combine(_folder.Path, "wwwroot", "lib", "eusign", "data")).FullName;
        File.Copy(Bundled("CAs.json"), Path.Combine(bundled, "CAs.json"));
        File.Copy(Bundled("CACertificates.p7b"), Path.Combine(bundled, "CACertificates.p7b"));
    }

    public void Dispose() => _folder.Dispose();

    [Fact]
    public async Task The_store_starts_from_the_bundled_copy_and_keeps_a_replaced_list_for_the_next_start()
    {
        var store = Store();
        var bundled = store.Current;
        var newer = Changed(bundled);

        await store.ReplaceAsync(newer, TestContext.Current.CancellationToken);

        Assert.Same(newer, store.Current);
        Assert.Equal(newer.ProvidersETag, Store().Current.ProvidersETag);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_folder.Path, "cache"), "*.tmp"));
    }

    [Fact]
    public void A_damaged_copy_in_the_cache_is_ignored_and_without_any_copy_nothing_starts()
    {
        var cache = Directory.CreateDirectory(Path.Combine(_folder.Path, "cache")).FullName;
        File.WriteAllText(Path.Combine(cache, "CAs.json"), "<html>error</html>");
        File.Copy(Bundled("CACertificates.p7b"), Path.Combine(cache, "CACertificates.p7b"));
        var logger = new RecordingLogger<TrustListStore>();

        Assert.True(Store(logger).Current.ProviderCount >= 30);
        Assert.Contains(logger.Messages, static m => m.StartsWith("Ignoring the trust list in", StringComparison.Ordinal));

        Directory.Delete(Path.Combine(_folder.Path, "wwwroot"), recursive: true);
        Assert.Throws<InvalidOperationException>(() => Store().Current);
    }

    [Fact]
    public async Task A_changed_list_replaces_the_current_one_and_the_same_one_changes_nothing()
    {
        var store = Store();
        var bundled = store.Current;
        var changed = Changed(bundled);

        var same = await RefreshAsync(store, Serve(bundled.Providers, bundled.Certificates), "Trust list is up to date");
        Assert.Same(bundled, store.Current);
        Assert.Equal([_options.TrustList.ProvidersUrl.ToString(), _options.TrustList.CertificatesUrl.ToString()], same);

        await RefreshAsync(store, Serve(changed.Providers, changed.Certificates), "Trust list updated");
        Assert.Equal(changed.ProvidersETag, store.Current.ProvidersETag);
    }

    [Fact]
    public async Task A_damaged_too_large_failed_or_plain_http_download_keeps_the_current_list()
    {
        var store = Store();
        var bundled = store.Current;

        await RefreshAsync(store, Serve(Encoding.UTF8.GetBytes("<html>error</html>"), bundled.Certificates), "Downloaded trust list rejected");
        await RefreshAsync(store, Serve(new byte[TrustList.MaxProvidersBytes + 1], bundled.Certificates), "Trust list refresh failed");
        await RefreshAsync(store, Serve(bundled.Providers, bundled.Certificates, announceLength: false, providersSize: TrustList.MaxProvidersBytes + 1), "Trust list refresh failed");
        await RefreshAsync(store, _ => new HttpResponseMessage(HttpStatusCode.BadGateway), "Trust list refresh failed");
        _options.TrustList.ProvidersUrl = new Uri("http://iit.com.ua/download/productfiles/CAs.json");
        var plain = await RefreshAsync(store, Serve(bundled.Providers, bundled.Certificates), "Trust list refresh failed");

        Assert.Same(bundled, store.Current);
        Assert.Empty(plain);
    }

    [Fact]
    public async Task A_list_with_a_new_authority_waits_for_the_operator_and_the_approval_is_audited()
    {
        var store = Store();
        var bundled = store.Current;
        using var root = NewRoot("CN=Підставний ЦСК");
        var brought = With(bundled, root);

        // Downloaded: held, the current list stays, the readiness check and the operator see it.
        await RefreshAsync(store, Serve(brought.Providers, brought.Certificates), "Downloaded trust list held");
        Assert.Same(bundled, store.Current);
        var audit = new RecordingAudit();
        var services = new ServiceCollection();
        audit.Register(services);
        await using var provider = services.BuildServiceProvider();
        var approval = new TrustListApproval(store, provider.GetRequiredService<IServiceScopeFactory>(), new RecordingLogger<TrustListApproval>());
        var pending = Assert.IsType<PendingTrustList>(approval.GetPending());
        var authority = Assert.Single(pending.Authorities);
        Assert.Equal((root.Subject, TrustList.Fingerprint(root)), (authority.Subject, authority.Fingerprint));
        Assert.Equal(bundled.CertificatesETag, Store().Current.CertificatesETag);

        // Only the list the operator reviewed is approved.
        Assert.Null(await approval.ApproveAsync(new string('0', 64), TestContext.Current.CancellationToken));
        Assert.NotNull(approval.GetPending());
        Assert.Equal(pending.Tag, (await approval.ApproveAsync(pending.Tag.ToUpperInvariant(), TestContext.Current.CancellationToken))?.Tag);

        Assert.Equal(brought.CertificatesETag, store.Current.CertificatesETag);
        Assert.Null(approval.GetPending());
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "cache", "pending")));
        var (action, details) = Assert.Single(audit.Entries);
        Assert.Equal("signing.trust-list-approved", action);
        Assert.Contains(TrustList.Fingerprint(root), details, StringComparison.Ordinal);

        // A server that still uses the old list takes the approved one at its next refresh, without asking again.
        var other = Store();
        await other.ReplaceAsync(bundled, TestContext.Current.CancellationToken);
        await RefreshAsync(other, Serve(brought.Providers, brought.Certificates), "Trust list updated");
        Assert.Equal(brought.CertificatesETag, other.Current.CertificatesETag);
    }

    [Fact]
    public async Task A_held_list_is_forgotten_when_the_source_publishes_the_current_one_and_removals_need_no_approval()
    {
        var store = Store();
        var bundled = store.Current;
        using var root = NewRoot("CN=Ще один ЦСК");
        var brought = With(bundled, root);

        await RefreshAsync(store, Serve(brought.Providers, brought.Certificates), "Downloaded trust list held");
        Assert.NotNull(store.Pending);
        await RefreshAsync(store, Serve(bundled.Providers, bundled.Certificates), "Trust list is up to date");
        Assert.Null(store.Pending);

        // A list that only drops a certificate brings nothing new: it becomes current at once.
        var fewer = Without(bundled);
        await RefreshAsync(store, Serve(fewer.Providers, fewer.Certificates), "Trust list updated");
        Assert.Equal(bundled.CertificateCount - 1, store.Current.CertificateCount);
        Assert.Null(store.Pending);
    }

    [Fact]
    public async Task Without_an_interval_nothing_is_downloaded()
    {
        _options.TrustList.RefreshInterval = TimeSpan.Zero;
        var requests = new List<string>();
        var factory = new Factory(request =>
        {
            requests.Add(request.RequestUri!.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        using var service = new TrustListRefreshService(Store(), factory, Options.Create(_options), TimeProvider.System, new RecordingLogger<TrustListRefreshService>());

        await service.StartAsync(TestContext.Current.CancellationToken);
        await service.ExecuteTask!;

        Assert.Empty(requests);
    }

    /// <summary>
    /// The path of a file of the bundled trust list copied next to the tests.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path.</returns>
    private static string Bundled(string name) => Path.Combine(AppContext.BaseDirectory, "TrustList", name);

    /// <summary>
    /// The same list with other bytes (a space more): a valid list with another version.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The changed list.</returns>
    private static TrustList Changed(TrustList list)
    {
        Assert.True(TrustList.TryCreate([.. list.Providers, (byte)' '], list.Certificates, DateTimeOffset.UtcNow, out var changed, out var error), error);
        return changed!;
    }

    /// <summary>
    /// A self-signed CA certificate (a root nobody trusted before).
    /// </summary>
    /// <param name="subject">Its subject.</param>
    /// <returns>The certificate.</returns>
    private static X509Certificate2 NewRoot(string subject)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest(subject, key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(5));
    }

    /// <summary>
    /// The list with its certificate bundle changed.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="change">The change of the bundle (as published: a PKCS#7 message of certificates only).</param>
    /// <returns>The changed list.</returns>
    private static TrustList WithBundle(TrustList list, Action<SignedCms> change)
    {
        var bundle = new SignedCms();
        bundle.Decode(list.Certificates);
        change(bundle);
        Assert.True(TrustList.TryCreate(list.Providers, bundle.Encode(), DateTimeOffset.UtcNow, out var changed, out var error), error);
        return changed!;
    }

    /// <summary>
    /// The list with one more certificate.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="added">The certificate.</param>
    /// <returns>The changed list.</returns>
    private static TrustList With(TrustList list, X509Certificate2 added) => WithBundle(list, bundle => bundle.AddCertificate(added));

    /// <summary>
    /// The list without its first certificate.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <returns>The changed list.</returns>
    private static TrustList Without(TrustList list) => WithBundle(list, static bundle => bundle.RemoveCertificate(bundle.Certificates[0]));

    /// <summary>
    /// Answers the two files of the list.
    /// </summary>
    /// <param name="providers">The providers file.</param>
    /// <param name="certificates">The certificates file.</param>
    /// <param name="announceLength">Whether the answer names its length.</param>
    /// <param name="providersSize">A size the providers file is padded to (a server that sends more than it said).</param>
    /// <returns>The answers.</returns>
    private static Func<HttpRequestMessage, HttpResponseMessage> Serve(byte[] providers, byte[] certificates, bool announceLength = true, int providersSize = 0)
        => request =>
        {
            var content = request.RequestUri!.AbsolutePath.EndsWith(".json", StringComparison.Ordinal) ? providers : certificates;
            if (providersSize > 0 && content == providers)
            {
                content = [.. content, .. new byte[providersSize - content.Length]];
            }

            HttpContent body = announceLength ? new ByteArrayContent(content) : new StreamContent(new UnknownLengthStream(content));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = body };
        };

    /// <summary>
    /// A store on the test folders.
    /// </summary>
    /// <param name="logger">The logger, if the test reads it.</param>
    /// <returns>The store.</returns>
    private TrustListStore Store(RecordingLogger<TrustListStore>? logger = null)
        => new(new WebEnvironment(_folder.Path), Options.Create(_options), logger ?? new RecordingLogger<TrustListStore>());

    /// <summary>
    /// Runs the refresh once (its first round starts at once) until it logged the outcome.
    /// </summary>
    /// <param name="store">The store.</param>
    /// <param name="answer">The answers of the servers.</param>
    /// <param name="outcome">The start of the message the round ends with.</param>
    /// <returns>The addresses requested.</returns>
    private async Task<List<string>> RefreshAsync(TrustListStore store, Func<HttpRequestMessage, HttpResponseMessage> answer, string outcome)
    {
        var requests = new List<string>();
        var logger = new RecordingLogger<TrustListRefreshService>();
        var factory = new Factory(request =>
        {
            lock (requests)
            {
                requests.Add(request.RequestUri!.ToString());
            }

            return answer(request);
        });
        using var service = new TrustListRefreshService(store, factory, Options.Create(_options), TimeProvider.System, logger);

        await service.StartAsync(TestContext.Current.CancellationToken);
        await Eventually.UntilAsync(() => logger.Messages.Any(m => m.StartsWith(outcome, StringComparison.Ordinal)), TimeSpan.FromSeconds(10), outcome);
        await service.StopAsync(TestContext.Current.CancellationToken);
        return requests;
    }

    /// <summary>
    /// A client factory whose clients answer through a function.
    /// </summary>
    /// <param name="answer">The answers.</param>
    private sealed class Factory(Func<HttpRequestMessage, HttpResponseMessage> answer) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(new Handler(answer));
    }

    /// <summary>
    /// A handler that answers through a function.
    /// </summary>
    /// <param name="answer">The answers.</param>
    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(answer(request));
    }

    /// <summary>
    /// A stream that does not tell its length (a server that sends no <c>Content-Length</c>).
    /// </summary>
    /// <param name="content">The content.</param>
    private sealed class UnknownLengthStream(byte[] content) : MemoryStream(content)
    {
        /// <inheritdoc />
        public override bool CanSeek => false;
    }
}
