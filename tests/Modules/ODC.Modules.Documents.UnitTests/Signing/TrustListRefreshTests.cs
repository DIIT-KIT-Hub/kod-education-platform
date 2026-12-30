using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.PublicApi;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The trust list the signing pages and the server's check use: the store reads the downloaded copy first and the
/// bundled one otherwise, keeps a replaced list on disk, and the refresh replaces it only with a valid, changed list
/// downloaded over HTTPS within its size that brings no CA certificate or server of a provider nobody trusted before;
/// such a list waits for the operator, whose approval lives in the master database (PostgreSQL) for every server.
/// </summary>
public sealed class TrustListRefreshTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content root (the cache folder) and the web root (the bundled copy) of the server under test.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// The folder of another server of the cabinet (its own cache, the same master database).
    /// </summary>
    private readonly TemporaryFolder _otherServer = new();

    /// <summary>
    /// The settings of the signing.
    /// </summary>
    private readonly SigningOptions _options = new() { TrustList = { CacheFolder = "cache", RefreshInterval = TimeSpan.FromHours(1) } };

    /// <summary>
    /// The audit entries written.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The test database.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The services the decisions resolve in their scopes: the master database and the audit.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TrustListRefreshTests"/> class with the bundled copy in the web root
    /// of both servers and an empty master database.
    /// </summary>
    /// <param name="database">The test database.</param>
    public TrustListRefreshTests(PostgresDatabase database)
    {
        _database = database;
        database.Reset();
        foreach (var root in new[] { _folder.Path, _otherServer.Path })
        {
            var bundled = Directory.CreateDirectory(Path.Combine(root, "wwwroot", "lib", "eusign", "data")).FullName;
            File.Copy(Bundled("CAs.json"), Path.Combine(bundled, "CAs.json"));
            File.Copy(Bundled("CACertificates.p7b"), Path.Combine(bundled, "CACertificates.p7b"));
        }

        var services = new ServiceCollection();
        _audit.Register(services);
        services.AddScoped(_ => new MasterDbContext(database.MasterOptions));
        _services = services.BuildServiceProvider();
    }

    public void Dispose()
    {
        _services.Dispose();
        _otherServer.Dispose();
        _folder.Dispose();
    }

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
    public async Task A_process_that_refreshes_nothing_follows_the_list_of_the_others_within_a_minute_r4_e02()
    {
        var clock = new FakeTimeProvider();
        var logger = new RecordingLogger<TrustListStore>();
        var worker = new TrustListStore(new WebEnvironment(_folder.Path), Options.Create(_options), logger, clock);
        var web = Store();
        var bundled = worker.Current;
        var newer = Changed(bundled);

        await web.ReplaceAsync(newer, TestContext.Current.CancellationToken);
        Assert.Same(bundled, worker.Current);

        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(newer.ProvidersETag, worker.Current.ProvidersETag);

        // The files that did not change are not read again: whoever compares the snapshot keeps their work.
        var taken = worker.Current;
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Same(taken, worker.Current);

        // A damaged copy leaves the list, whatever was written there last.
        var file = Path.Combine(_folder.Path, "cache", "CAs.json");
        await File.WriteAllTextAsync(file, "<html>error</html>", TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Same(taken, worker.Current);

        // The same damaged copy is told once.
        clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Same(taken, worker.Current);
        Assert.Single(logger.Messages, static m => m.StartsWith("Ignoring the trust list in", StringComparison.Ordinal));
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
        var approval = Approval(store);
        var pending = Assert.IsType<PendingTrustListDto>(await approval.GetPendingAsync(TestContext.Current.CancellationToken));
        var authority = Assert.Single(pending.Authorities);
        Assert.Equal((root.Subject, TrustList.Fingerprint(root)), (authority.Subject, authority.Fingerprint));
        Assert.Empty(pending.Servers);
        Assert.Equal(bundled.CertificatesETag, Store().Current.CertificatesETag);

        // Only the list the operator reviewed is approved.
        Assert.Null(await approval.ApproveAsync(new string('0', 64), TestContext.Current.CancellationToken));
        Assert.NotNull(await approval.GetPendingAsync(TestContext.Current.CancellationToken));
        Assert.Equal(pending.Tag, (await approval.ApproveAsync(pending.Tag.ToUpperInvariant(), TestContext.Current.CancellationToken))?.Tag);

        Assert.Equal(brought.CertificatesETag, store.Current.CertificatesETag);
        Assert.Null(await approval.GetPendingAsync(TestContext.Current.CancellationToken));
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "cache", "pending")));
        var (action, details) = Assert.Single(_audit.Entries);
        Assert.Equal("signing.trust-list-approved", action);
        Assert.Contains(TrustList.Fingerprint(root), details, StringComparison.Ordinal);
        Assert.Contains((TrustApprovalKind.Certificate, TrustList.Fingerprint(root)), await ApprovalsAsync());
        Assert.Contains((TrustApprovalKind.Providers, TrustListStore.ProvidersDigestOf(brought)), await ApprovalsAsync());

        // Another server (a cache of its own, no file of the approval) takes the approved list at its next refresh,
        // without asking again: the decision is the master database's.
        var other = Store(root: _otherServer.Path);
        Assert.Equal(bundled.CertificatesETag, other.Current.CertificatesETag);
        await RefreshAsync(other, Serve(brought.Providers, brought.Certificates), "Trust list updated");
        Assert.Equal(brought.CertificatesETag, other.Current.CertificatesETag);
    }

    [Fact]
    public async Task A_list_with_a_new_server_of_a_provider_waits_for_the_operator_too()
    {
        // Review R3-T06: the relay and the IIT library contact the servers of the provider list.
        var store = Store();
        var bundled = store.Current;
        const string Server = "ocsp.new-provider.example.ua";
        Assert.False(bundled.ContainsHost(Server));
        var brought = WithServer(bundled, Server);

        await RefreshAsync(store, Serve(brought.Providers, brought.Certificates), "Downloaded trust list held");
        Assert.Same(bundled, store.Current);
        Assert.False(store.Current.ContainsHost(Server));
        var approval = Approval(store);
        var pending = Assert.IsType<PendingTrustListDto>(await approval.GetPendingAsync(TestContext.Current.CancellationToken));
        Assert.Empty(pending.Authorities);
        Assert.Equal([Server], pending.Servers);

        Assert.NotNull(await approval.ApproveAsync(pending.Tag, TestContext.Current.CancellationToken));
        Assert.True(store.Current.ContainsHost(Server));
        Assert.Contains(Server, Assert.Single(_audit.Entries).Details, StringComparison.Ordinal);
        Assert.Contains((TrustApprovalKind.Host, Server), await ApprovalsAsync());

        // The tag covers the provider list too: the same certificates with other servers are another list.
        Assert.NotEqual(TrustListStore.TagOf(bundled), TrustListStore.TagOf(brought));
        Assert.Equal(bundled.CertificatesETag, brought.CertificatesETag);
    }

    [Fact]
    public async Task A_list_the_operator_approved_on_another_server_is_taken_here_at_once()
    {
        using var root = NewRoot("CN=Новий ЦСК");
        var here = Store();
        var there = Store(root: _otherServer.Path);
        var brought = WithServer(With(here.Current, root), "cmp.new-provider.example.ua");

        // Both servers downloaded the list and hold it.
        await RefreshAsync(here, Serve(brought.Providers, brought.Certificates), "Downloaded trust list held");
        await RefreshAsync(there, Serve(brought.Providers, brought.Certificates), "Downloaded trust list held");
        var tag = Assert.IsType<PendingTrustListDto>(await Approval(there).GetPendingAsync(TestContext.Current.CancellationToken)).Tag;

        // The operator approves it on this server; the other one sees the decision the next time it is asked.
        Assert.NotNull(await Approval(here).ApproveAsync(tag, TestContext.Current.CancellationToken));
        Assert.Null(await Approval(there).GetPendingAsync(TestContext.Current.CancellationToken));
        Assert.Equal(brought.CertificatesETag, there.Current.CertificatesETag);
        Assert.True(there.Current.ContainsHost("cmp.new-provider.example.ua"));
        Assert.Null(there.Pending);
        Assert.Single(_audit.Entries);
    }

    [Fact]
    public async Task An_approval_racing_another_of_a_common_new_certificate_keeps_every_other_approval_of_its_list()
    {
        // Review R5-V08: two operators approve at the same moment two lists that bring the same new CA certificate. The
        // other operator's transaction writes the certificate first; this approval still writes its server and its
        // provider list, so the list it audits as approved is approved for every server.
        using var root = NewRoot("CN=Спільний новий ЦСК");
        var store = Store();
        var list = WithServer(With(store.Current, root), "ocsp.second-provider.example.ua");
        var token = TestContext.Current.CancellationToken;
        var decisions = Decisions(store);
        var novelty = await decisions.NoveltyAsync(list, token);
        Assert.Contains(TrustList.Fingerprint(root), novelty.Certificates);

        await using (var other = new MasterDbContext(_database.MasterOptions))
        {
            await using var transaction = await other.Database.BeginTransactionAsync(token);
            other.Set<TrustApproval>().Add(new TrustApproval(TrustApprovalKind.Certificate, TrustList.Fingerprint(root), root.Subject, new string('a', 64), DateTimeOffset.UtcNow));
            await other.SaveChangesAsync(token);

            // This approval meets the other one's row on the unique index and waits for it while it is not committed. The
            // other one commits only once the server shows the approval's INSERT waiting for that lock, so the race is
            // the one the test means every time, not whichever came first (review R5-Y08).
            var approving = decisions.RecordAsync(list, novelty, "Список довіри, схвалений одночасно з іншим", token);
            await Eventually.UntilAsync(() => InsertWaitsForLockAsync(approving), TimeSpan.FromSeconds(30), "The approval's INSERT waits for the other operator's uncommitted certificate");
            Assert.False(approving.IsCompleted);
            await transaction.CommitAsync(token);
            await approving;
        }

        var approvals = await ApprovalsAsync();
        Assert.Single(approvals, a => a == (TrustApprovalKind.Certificate, TrustList.Fingerprint(root)));
        Assert.Contains((TrustApprovalKind.Host, "ocsp.second-provider.example.ua"), approvals);
        Assert.Contains((TrustApprovalKind.Providers, TrustListStore.ProvidersDigestOf(list)), approvals);
        Assert.True((await decisions.NoveltyAsync(list, token)).IsEmpty);
        Assert.Equal("signing.trust-list-approved", Assert.Single(_audit.Entries).Action);

        // Approving the same again writes nothing twice and is no failure.
        await decisions.RecordAsync(list, novelty, "Те саме ще раз", token);
        Assert.Equal(approvals.Count, (await ApprovalsAsync()).Count);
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
        var store = Store();
        using var service = new TrustListRefreshService(store, Decisions(store), factory, Options.Create(_options), TimeProvider.System, new RecordingLogger<TrustListRefreshService>());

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
        return changed;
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
        return changed;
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
    /// The list with one more provider whose server nobody trusted before.
    /// </summary>
    /// <param name="list">The list.</param>
    /// <param name="server">The server's DNS name.</param>
    /// <returns>The changed list.</returns>
    private static TrustList WithServer(TrustList list, string server)
    {
        var providers = JsonNode.Parse(Encoding.UTF8.GetString(list.Providers).TrimStart('﻿'))!.AsArray();
        providers.Add(new JsonObject { ["issuerCNs"] = new JsonArray("Новий надавач"), ["address"] = server, ["ocspAccessPointAddress"] = $"http://{server}/services/ocsp/" });
        Assert.True(TrustList.TryCreate(Encoding.UTF8.GetBytes(providers.ToJsonString()), list.Certificates, DateTimeOffset.UtcNow, out var changed, out var error), error);
        return changed;
    }

    /// <summary>
    /// A store on the test folders of a server.
    /// </summary>
    /// <param name="logger">The logger, if the test reads it.</param>
    /// <param name="root">The server's content root (the one under test when null).</param>
    /// <returns>The store.</returns>
    private TrustListStore Store(RecordingLogger<TrustListStore>? logger = null, string? root = null)
        => new(new WebEnvironment(root ?? _folder.Path), Options.Create(_options), logger ?? new RecordingLogger<TrustListStore>());

    /// <summary>
    /// The operator's decisions of a server, in the test's master database.
    /// </summary>
    /// <param name="store">The server's store.</param>
    /// <returns>The decisions.</returns>
    private TrustDecisions Decisions(TrustListStore store) => new(store, _services.GetRequiredService<IServiceScopeFactory>(), TimeProvider.System);

    /// <summary>
    /// The approval of held lists of a server.
    /// </summary>
    /// <param name="store">The server's store.</param>
    /// <returns>The approval.</returns>
    private TrustListApproval Approval(TrustListStore store) => new(store, Decisions(store), new RecordingLogger<TrustListApproval>());

    /// <summary>
    /// The approvals the master database keeps.
    /// </summary>
    /// <returns>Their kinds and values.</returns>
    private async Task<List<(TrustApprovalKind Kind, string Value)>> ApprovalsAsync()
    {
        await using var master = new MasterDbContext(_database.MasterOptions);
        var rows = await master.Set<TrustApproval>().Select(static a => new { a.Kind, a.Value }).ToListAsync(TestContext.Current.CancellationToken);
        return [.. rows.Select(static r => (r.Kind, r.Value))];
    }

    /// <summary>
    /// Whether a session of the master database waits for a lock in an <c>INSERT</c> into the approvals (the unique
    /// index waiting for another transaction's row). A failed approval stops the wait at once with its own failure.
    /// </summary>
    /// <param name="approving">The approval under way.</param>
    /// <returns>Whether it waits.</returns>
    private async Task<bool> InsertWaitsForLockAsync(Task approving)
    {
        if (approving.IsFaulted)
        {
            await approving;
        }

        await using var master = new MasterDbContext(_database.MasterOptions);
        return await master.Database
            .SqlQueryRaw<int>("SELECT count(*)::int AS \"Value\" FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid() AND wait_event_type = 'Lock' AND query LIKE 'INSERT INTO trust_list_approvals%'")
            .SingleAsync(TestContext.Current.CancellationToken) > 0;
    }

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
        using var service = new TrustListRefreshService(store, Decisions(store), factory, Options.Create(_options), TimeProvider.System, logger);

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
