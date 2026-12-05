using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing;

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
        => new(new Environment(_folder.Path), Options.Create(_options), logger ?? new RecordingLogger<TrustListStore>());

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
    /// A web host environment on the test folder.
    /// </summary>
    /// <param name="root">The content root.</param>
    private sealed class Environment(string root) : IWebHostEnvironment
    {
        /// <inheritdoc />
        public string WebRootPath { get; set; } = Path.Combine(root, "wwwroot");

        /// <inheritdoc />
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "ODC.Web";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = root;

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Development";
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

    /// <summary>
    /// A logger that keeps the formatted messages.
    /// </summary>
    /// <typeparam name="T">The category.</typeparam>
    private sealed class RecordingLogger<T> : ILogger<T>
    {
        /// <summary>
        /// The messages written so far.
        /// </summary>
        private readonly List<string> _messages = [];

        /// <summary>
        /// Gets a copy of the messages written so far.
        /// </summary>
        public IReadOnlyList<string> Messages
        {
            get
            {
                lock (_messages)
                {
                    return [.. _messages];
                }
            }
        }

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
            => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            lock (_messages)
            {
                _messages.Add(formatter(state, exception));
            }
        }
    }
}
