using System.Diagnostics.Metrics;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Scanning;

/// <summary>
/// What an upload path is told: malware is refused and audited without its name for the sender, a file nobody scanned is
/// refused or let through as the operator chose, and without a scanner nothing changes.
/// </summary>
public sealed class UploadScanTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The content of the uploads.
    /// </summary>
    private static readonly byte[] Content = [1, 2, 3, 4];

    /// <summary>
    /// The cabinet.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The scanner.
    /// </summary>
    private readonly ScriptedFileScanner _scanner = new();

    /// <summary>
    /// The audit entries.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// What was logged.
    /// </summary>
    private readonly RecordingLogger<UploadScan> _log = new();

    /// <summary>
    /// The settings.
    /// </summary>
    private readonly AntivirusOptions _options = new() { Host = "clamd.internal" };

    /// <summary>
    /// The outcomes counted by the metric.
    /// </summary>
    private readonly List<string> _counted = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="UploadScanTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public UploadScanTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_clean_file_is_scanned_whole_and_left_where_it_was()
    {
        var upload = Upload();
        upload.Content.Position = 2;

        Assert.Null(await RefuseAsync(upload));

        Assert.Equal(2, upload.Content.Position);
        var (kind, content) = Assert.Single(_scanner.Scanned);
        Assert.Equal("document", kind);
        Assert.Equal(Content[2..], content);
        Assert.Empty(_audit.Entries);
        Assert.Empty(_log.Messages);
    }

    [Fact]
    public async Task Malware_is_refused_without_its_name_and_audited_with_the_digest()
    {
        _scanner.Answer = ScanResult.Infected("Eicar-Signature");

        var refused = await RefuseAsync(Upload());

        Assert.NotNull(refused);
        Assert.Equal((UploadScan.InfectedCode, ErrorType.Validation), (refused.Code, refused.Type));
        Assert.DoesNotContain("Eicar", refused.Message, StringComparison.Ordinal);
        var (action, details) = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.MalwareRefused, action);
        Assert.Equal($"document; 4 B; SHA-256 {Convert.ToHexStringLower(SHA256.HashData(Content))}; Eicar-Signature", details);
        Assert.DoesNotContain("secret-name", string.Join('\n', _log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_nobody_scanned_is_refused_for_now_and_logged_once_a_minute()
    {
        _scanner.Answer = ScanResult.Unavailable("clamd did not answer in time");
        var services = Services();

        var refused = await services.Get<UploadScan>().RefuseAsync(Upload(), "document", AuditTrail.Organization, TestContext.Current.CancellationToken);
        _ = await services.Get<UploadScan>().RefuseAsync(Upload(), "document", AuditTrail.Organization, TestContext.Current.CancellationToken);

        Assert.NotNull(refused);
        Assert.Equal((UploadScan.UnavailableCode, ErrorType.Unavailable), (refused.Code, refused.Type));
        Assert.NotNull(refused.RetryAfter);
        Assert.Empty(_audit.Entries);
        Assert.Contains("clamd.internal:3310", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_operator_may_accept_a_file_nobody_scanned_and_it_is_audited()
    {
        _options.WhenUnavailable = UnscannedUploads.Accept;
        _scanner.Answer = ScanResult.Unavailable("clamd did not answer in time");

        Assert.Null(await RefuseAsync(Upload()));

        Assert.Equal((AuditActions.UploadNotScanned, "document; 4 B; clamd did not answer in time"), Assert.Single(_audit.Entries));

        // Malware is refused whatever the setting says.
        _scanner.Answer = ScanResult.Infected("Eicar-Signature");
        Assert.Equal(UploadScan.InfectedCode, (await RefuseAsync(Upload()))?.Code);
    }

    [Fact]
    public async Task A_file_the_scanner_gave_up_is_refused_whatever_the_setting_says_r8_e04()
    {
        _options.WhenUnavailable = UnscannedUploads.Accept;
        _scanner.Answer = ScanResult.TooComplex("Heuristics.Limits.Exceeded.MaxFiles");

        var refused = await RefuseAsync(Upload());

        Assert.Equal((UploadScan.TooComplexCode, ErrorType.Validation), (refused?.Code, refused?.Type));
        Assert.Empty(_audit.Entries);
        Assert.Contains("Heuristics.Limits.Exceeded.MaxFiles", Assert.Single(_log.Messages), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_scanner_a_file_is_not_even_read()
    {
        _scanner.IsConfigured = false;
        _scanner.Answer = ScanResult.Infected("Eicar-Signature");

        Assert.Null(await RefuseAsync(Upload()));

        Assert.Empty(_scanner.Scanned);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task One_person_never_holds_the_scans_of_everybody_r4_e01()
    {
        // Even an operator who accepts unscanned files takes none because its sender filled a line of their own.
        _options.WhenUnavailable = UnscannedUploads.Accept;
        using var shares = new ScanFairness(Options.Create(_options)) { PersonWait = TimeSpan.FromMilliseconds(50) };
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _scanner.Meanwhile = kind => kind == "slow" ? release.Task : Task.CompletedTask;
        var greedy = Person("Jwt", AppClaimTypes.Subject);

        var first = SendAsync(shares, greedy, "slow");
        var second = SendAsync(shares, greedy, "slow");
        var third = await SendAsync(shares, greedy, "document");

        Assert.Equal((UploadScan.UnavailableCode, ErrorType.Unavailable), (third?.Code, third?.Type));
        Assert.Equal(2, _scanner.Scanned.Count);
        Assert.Empty(_audit.Entries);

        // A colleague, a person invited to sign and somebody who is not signed in are served at once.
        Assert.Null(await SendAsync(shares, Person("Jwt", AppClaimTypes.Subject), "document"));
        Assert.Null(await SendAsync(shares, Person(ExternalSignerDefaults.AuthenticationScheme, ExternalSignerDefaults.InvitationClaim), "document"));
        Assert.Null(await SendAsync(shares, new ClaimsPrincipal(new ClaimsIdentity()), "document"));

        release.SetResult();
        Assert.Null(await first);
        Assert.Null(await second);
        Assert.Null(await SendAsync(shares, greedy, "document"));
    }

    [Fact]
    public async Task Every_answer_is_counted_by_its_outcome()
    {
        await using var container = new ServiceCollection().AddMetrics().BuildServiceProvider();
        var factory = container.GetRequiredService<IMeterFactory>();
        var metrics = new OdcMetrics(factory);
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, meterListener) =>
            {
                if (ReferenceEquals(instrument.Meter.Scope, factory) && instrument.Name == "odc.files.scanned")
                {
                    meterListener.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) => _counted.Add((string)tags[0].Value!));
        listener.Start();

        foreach (var answer in new[] { ScanResult.Clean, ScanResult.Infected("x"), ScanResult.TooComplex("z"), ScanResult.Unavailable("y") })
        {
            _scanner.Answer = answer;
            _ = await Services(metrics).Get<UploadScan>().RefuseAsync(Upload(), "document", AuditTrail.Platform, TestContext.Current.CancellationToken);
        }

        Assert.Equal(["clean", "infected", "too-complex", "unavailable"], _counted);
    }

    /// <summary>
    /// A small file.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Upload() => new(new MemoryStream(Content), "secret-name.pdf", "application/pdf", 4);

    /// <summary>
    /// A person of a request.
    /// </summary>
    /// <param name="scheme">How they were signed in.</param>
    /// <param name="claim">The claim that names them.</param>
    /// <returns>The person, somebody else each time.</returns>
    private static ClaimsPrincipal Person(string scheme, string claim) => new(new ClaimsIdentity([new Claim(claim, Guid.NewGuid().ToString())], scheme));

    /// <summary>
    /// Asks about a file of a person.
    /// </summary>
    /// <param name="shares">The shares of the server.</param>
    /// <param name="person">The person.</param>
    /// <param name="kind">What the file is.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Task<Error?> SendAsync(ScanFairness shares, ClaimsPrincipal person, string kind)
        => _world.As(_world.EmployeeA, services =>
        {
            Register(services);
            services.AddSingleton(shares);
            services.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = person } });
        }).Get<UploadScan>().RefuseAsync(Upload(), kind, AuditTrail.Organization, TestContext.Current.CancellationToken);

    /// <summary>
    /// Asks about a document of organization A.
    /// </summary>
    /// <param name="upload">The file.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private Task<Error?> RefuseAsync(FileUpload upload)
        => Services().Get<UploadScan>().RefuseAsync(upload, "document", AuditTrail.Organization, TestContext.Current.CancellationToken);

    /// <summary>
    /// The services of an employee of A with the scripted scanner.
    /// </summary>
    /// <param name="metrics">The metrics, when the test counts.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services Services(OdcMetrics? metrics = null) => _world.As(_world.EmployeeA, services =>
    {
        Register(services);
        if (metrics is not null)
        {
            services.AddSingleton(metrics);
        }
    });

    /// <summary>
    /// Registers what the tests script and record.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Register(IServiceCollection services)
    {
        _audit.Register(services);
        services.AddSingleton<IFileScanner>(_scanner);
        services.AddSingleton(Options.Create(_options));
        services.AddSingleton<ILogger<UploadScan>>(_log);
    }
}
