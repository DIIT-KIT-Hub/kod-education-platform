using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Queries.GetCaseEvidence;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.CaseFiles.Queries.DownloadCaseArchive;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The evidence records of closed cases: when they are stamped and renewed, which stamps are refused, what a verification
/// finds and what becomes of a record with its case.
/// </summary>
public sealed class CaseEvidenceTests : CaseFileTestBase, IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The host of the authority.
    /// </summary>
    private const string Host = "tsa.example.com";

    /// <summary>
    /// The provider of the time-stamps.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// Its server.
    /// </summary>
    private readonly ScriptedStampAuthority _server;

    /// <summary>
    /// Initializes a new instance of the <see cref="CaseEvidenceTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public CaseEvidenceTests(PostgresDatabase database)
        : base(database)
    {
        _server = new ScriptedStampAuthority(World.Clock) { Service = TimeStamps.Service(_authority, World.Clock.Now) };
        World.Signing.AllowedHosts = [Host];
        World.Preservation.Enabled = true;
        World.Preservation.AuthorityUrl = $"http://{Host}/tsp";
        World.Configure = services =>
        {
            services.AddSingleton<IWebHostEnvironment>(new WebEnvironment(Path.GetTempPath()));
            services.AddSingleton<IHttpClientFactory>(_server);
            services.AddSingleton(_authority.Trust);
        };
    }

    [Fact]
    public async Task A_closed_case_is_stamped_once_and_its_record_verifies()
    {
        var id = await OpenCaseAsync();
        await FileAsync(await SignedAsync(), id);
        _ = await StampAsync();
        Assert.Empty(_server.Asked);

        await CloseAsync(id);
        Assert.Equal(CaseEvidenceState.Waiting, (await StateAsync(id)).State);
        Assert.Equal((0, 0), await StampAsync());
        _ = await StampAsync();

        Assert.Single(_server.Asked);
        var state = await StateAsync(id);
        Assert.Equal((CaseEvidenceState.Kept, 2, 0, null), (state.State, state.FileCount, state.RenewalCount, state.Failure));
        Assert.Equal(World.Clock.Now, state.FirstStampedAt);
        Assert.Single(World.Audit.Actions(), AuditActions.CaseEvidenceStamped);

        var check = await VerifyAsync(id);
        Assert.Equal((true, null, 2), (check.IsValid, check.Problem, check.FileCount));
        Assert.True(Assert.Single(check.Stamps).CoversFiles);
        Assert.Contains(AuditActions.CaseEvidenceVerified, World.Audit.Actions());
    }

    [Fact]
    public async Task A_record_is_renewed_before_the_certificate_ends_and_with_a_new_tree_for_a_stronger_digest()
    {
        var (id, _) = await ClosedAsync();
        _ = await StampAsync();
        var renewAt = (await StateAsync(id)).RenewAt!.Value;

        World.Clock.Now = renewAt.AddMinutes(-1);
        _ = await StampAsync();
        Assert.Single(_server.Asked);

        World.Clock.Now = renewAt;
        Assert.Equal(CaseEvidenceState.RenewalDue, (await StateAsync(id)).State);
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await StampAsync();
        Assert.Equal((CaseEvidenceState.Kept, 1), ((await StateAsync(id)).State, (await StateAsync(id)).RenewalCount));

        // A stronger digest needs no renewal to be due; a weaker one later changes nothing.
        World.Preservation.DigestAlgorithm = "SHA-512";
        Pass(TimeSpan.FromDays(1));
        _ = await StampAsync();
        World.Preservation.DigestAlgorithm = "SHA-256";
        Pass(TimeSpan.FromDays(1));
        _ = await StampAsync();

        Assert.Equal(3, _server.Asked.Count);
        Assert.Equal(SHA512.HashSizeInBytes, _server.Asked[^1].Length);
        Assert.Equal((EvidenceDigest.Sha512, 2), ((await StateAsync(id)).Digest, (await StateAsync(id)).RenewalCount));
        var check = await VerifyAsync(id);
        Assert.Null(check.Problem);
        Assert.Equal([true, false, true], check.Stamps.Select(static s => s.CoversFiles));
    }

    [Fact]
    public async Task A_token_of_another_request_or_authority_is_never_kept()
    {
        var (id, _) = await ClosedAsync();
        using var stranger = new TestAuthority("Чужий ЦСК");
        using var foreign = TimeStamps.Service(stranger, World.Clock.Now);
        using var ordinary = TimeStamps.Service(_authority, World.Clock.Now, true, TimeStamps.OcspSigning);
        var service = _server.Service;

        _server.Nonce = [0x40, 1, 2, 3];
        await RefusedAsync(id, EvidenceFailure.StampInvalid);
        _server.Nonce = null;
        _server.Imprint = SHA256.HashData("інше"u8);
        await RefusedAsync(id, EvidenceFailure.StampInvalid);
        _server.Imprint = null;
        _server.Service = foreign;
        await RefusedAsync(id, EvidenceFailure.AuthorityUntrusted);
        _server.Service = ordinary;
        await RefusedAsync(id, EvidenceFailure.AuthorityUntrusted);
        _server.Service = service;
        _server.PkiStatus = 2;
        await RefusedAsync(id, EvidenceFailure.AuthorityRefused);
        _server.Body = new byte[TimeStampAuthority.MaxAnswerSize + 1];
        await RefusedAsync(id, EvidenceFailure.StampInvalid);

        // Each new reason is audited once; the same one again is not.
        Assert.Equal(4, World.Audit.Actions().Count(static a => a == AuditActions.CaseEvidenceFailed));
        Assert.Equal(VerifyCaseEvidenceHandler.MissingCode, (await Member(Keeper).SendAsync(new VerifyCaseEvidenceCommand(id))).Error?.Code);
    }

    [Fact]
    public async Task An_authority_that_does_not_answer_ends_the_round_and_is_asked_again_after_growing_pauses()
    {
        var (first, _) = await ClosedAsync();
        _ = await ClosedAsync("01-06");
        _server.Status = HttpStatusCode.ServiceUnavailable;

        _ = await StampAsync();
        Assert.Single(_server.Asked);
        var state = await StateAsync(first);
        Assert.Equal((CaseEvidenceState.Waiting, EvidenceFailure.AuthorityUnavailable), (state.State, state.Failure));
        Assert.Equal(World.Clock.Now + CaseEvidence.FirstPause, state.NextAttemptAt);
        Assert.DoesNotContain(AuditActions.CaseEvidenceFailed, World.Audit.Actions());

        _server.Status = HttpStatusCode.OK;
        World.Clock.Now += CaseEvidence.FirstPause;
        _ = await StampAsync();
        Assert.Equal(3, _server.Asked.Count);
        Assert.Null((await StateAsync(first)).Failure);
    }

    [Fact]
    public void The_pauses_double_up_to_a_day()
    {
        var evidence = new CaseEvidence(Guid.NewGuid());
        var now = DocumentWorld.Start;

        Assert.True(evidence.Fail(EvidenceFailure.AuthorityUnavailable, now));
        Assert.Equal(now.AddMinutes(15), evidence.NextAttemptAt);
        Assert.False(evidence.Fail(EvidenceFailure.AuthorityUnavailable, now));
        Assert.Equal(now.AddMinutes(30), evidence.NextAttemptAt);
        for (var attempt = 0; attempt < 40; attempt++)
        {
            _ = evidence.Fail(EvidenceFailure.AuthorityUnavailable, now);
        }

        Assert.Equal(now + CaseEvidence.LongestPause, evidence.NextAttemptAt);
    }

    [Fact]
    public async Task An_authority_outside_the_trust_list_and_the_settings_is_not_asked()
    {
        var (id, _) = await ClosedAsync();
        World.Preservation.AuthorityUrl = $"http://{Host}:8081/tsp";

        await RefusedAsync(id, EvidenceFailure.AuthorityNotAllowed);

        Assert.Empty(_server.Asked);
    }

    [Fact]
    public async Task A_damaged_file_is_not_stamped_and_alerts_once()
    {
        var (id, document) = await ClosedAsync();
        World.Files.Stored[await KeyAsync(document)] = "інший вміст"u8.ToArray();

        Assert.Equal((0, 1), await StampAsync());

        Assert.Empty(_server.Asked);
        Assert.Equal(EvidenceFailure.FileDamaged, (await StateAsync(id)).Failure);
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
        Assert.DoesNotContain(AuditActions.CaseEvidenceFailed, World.Audit.Actions());
    }

    [Fact]
    public async Task A_damaged_file_puts_off_the_stronger_tree_but_not_the_renewal()
    {
        var (id, document) = await ClosedAsync();
        _ = await StampAsync();
        var renewAt = (await StateAsync(id)).RenewAt!.Value;
        World.Files.Stored[await KeyAsync(document)] = "інший вміст"u8.ToArray();
        World.Preservation.DigestAlgorithm = "SHA-512";

        _ = await StampAsync();
        Assert.Equal((EvidenceFailure.FileDamaged, 0), ((await StateAsync(id)).Failure, (await StateAsync(id)).RenewalCount));

        World.Clock.Now = renewAt;
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await StampAsync();
        Assert.Equal((EvidenceDigest.Sha256, 1), ((await StateAsync(id)).Digest, (await StateAsync(id)).RenewalCount));
    }

    [Fact]
    public async Task A_verification_names_the_document_whose_file_changed()
    {
        var (id, document) = await ClosedAsync();
        _ = await StampAsync();
        World.Files.Stored[await KeyAsync(document)] = "інший вміст"u8.ToArray();

        var check = await VerifyAsync(id);

        Assert.Equal((false, EvidenceProblem.FileChanged), (check.IsValid, check.Problem));
        Assert.NotNull(check.DocumentNumber);
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
    }

    [Fact]
    public async Task A_renewal_that_is_late_is_counted_for_the_readiness()
    {
        var (id, _) = await ClosedAsync();
        _ = await StampAsync();
        var renewAt = (await StateAsync(id)).RenewAt!.Value;
        _server.Status = HttpStatusCode.ServiceUnavailable;

        World.Clock.Now = renewAt.AddDays(World.Preservation.OverdueAfterDays);
        Assert.Equal(0, (await StampAsync()).Overdue);
        World.Clock.Now += TimeSpan.FromDays(1);
        Assert.Equal(1, (await StampAsync()).Overdue);
    }

    [Fact]
    public async Task A_process_that_stamps_nothing_tells_of_a_late_renewal_too()
    {
        var (id, _) = await ClosedAsync();
        _ = await StampAsync();
        World.Clock.Now = (await StateAsync(id)).RenewAt!.Value.AddDays(World.Preservation.OverdueAfterDays + 1);
        await using var services = new ServiceCollection()
            .AddScoped<OrganizationContext>()
            .AddScoped(_ => World.OpenContext())
            .BuildServiceProvider();
        var alerts = new EvidenceAlerts();

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, new EvidenceAlerts(), isEnabled: false));
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));

        // Renewed by the worker since: the answer of the databases is enough for a minute.
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        Assert.Equal(0, (await StampAsync()).Overdue);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));
        Pass(OrganizationAlerts.ReadingInterval);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, alerts));
    }

    [Fact]
    public async Task The_archive_package_holds_the_record_and_the_list_it_covers()
    {
        var (id, _) = await ClosedAsync();
        _ = await StampAsync();

        using var content = new MemoryStream();
        await (await Member(Keeper).SendAsync(new DownloadCaseArchiveQuery(id))).Ok().WriteAsync(content, Token);
        content.Position = 0;
        await using var zip = new ZipArchive(content, ZipArchiveMode.Read);

        Assert.Equal("manifest.json", zip.Entries[^1].FullName);
        Assert.NotNull(zip.GetEntry("evidence/README.txt"));
        Assert.True(EvidenceRecord.TryDecode(Read(zip, "evidence/record.ers"), out var record));
        var list = Read(zip, "evidence/objects.json");
        var covered = JsonElement.Parse(list).GetProperty("files").EnumerateArray().Select(static f => f.GetProperty("sha256").GetString()).ToHashSet(StringComparer.Ordinal);
        var files = zip.Entries.Select(e => Read(zip, e.FullName))
            .Where(f => covered.Contains(Convert.ToHexStringLower(SHA256.HashData(f))))
            .DistinctBy(static f => Convert.ToHexStringLower(SHA256.HashData(f)))
            .ToList();

        // What the package holds is enough to verify the record, without the cabinet.
        Assert.Equal(2, files.Count);
        Assert.Null(EvidenceRecordCheck.Check(record, digest => [.. files.Append(list).Select(f => EvidenceDigests.Hash(digest, f))]).Problem);
    }

    [Fact]
    public async Task A_destroyed_case_loses_its_record()
    {
        var (id, _) = await ExpiredAsync();
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await StampAsync();
        Assert.True(await Dated.CaseEvidence.AnyAsync(Token));

        _ = await BeginAsync(id);
        World.Clock.Now += TimeSpan.FromDays(900);
        _ = await StampAsync();
        Assert.Single(_server.Asked);
        Assert.Equal(1, await DestroyAsync());

        Assert.False(await Dated.CaseEvidence.AnyAsync(Token));
        Assert.False(await Dated.CaseEvidenceFiles.AnyAsync(Token));
        Assert.True(await Dated.DestroyedDocuments.AnyAsync(Token));
    }

    [Fact]
    public async Task Only_whoever_keeps_the_case_sees_and_verifies_its_record()
    {
        var (id, _) = await ClosedAsync();
        _ = await StampAsync();

        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new GetCaseEvidenceQuery(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new VerifyCaseEvidenceCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new GetCaseEvidenceQuery(Guid.NewGuid()))).Failure());
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _server.Service.Dispose();
        _authority.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// Reads an entry of a package.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="name">The entry.</param>
    /// <returns>Its content.</returns>
    private static byte[] Read(ZipArchive zip, string name)
    {
        using var source = zip.GetEntry(name)!.Open();
        using var content = new MemoryStream();
        source.CopyTo(content);
        return content.ToArray();
    }

    /// <summary>
    /// Asks the readiness as the probe does: the check is made anew each time, the alerts are the process's.
    /// </summary>
    /// <param name="services">The services of the process.</param>
    /// <param name="alerts">Its alerts.</param>
    /// <param name="isEnabled">Whether the cases are stamped.</param>
    /// <returns>The status.</returns>
    private async Task<HealthStatus> StatusAsync(ServiceProvider services, EvidenceAlerts alerts, bool isEnabled = true)
    {
        var check = new EvidenceHealthCheck(
            alerts,
            Member(Keeper).Get<OrganizationRegistry>(),
            new OrganizationScopes(services.GetRequiredService<IServiceScopeFactory>(), new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance),
            Options.Create(new PreservationOptions { Enabled = isEnabled, OverdueAfterDays = World.Preservation.OverdueAfterDays }),
            World.Clock,
            NullLogger<EvidenceHealthCheck>.Instance);
        return (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status;
    }

    /// <summary>
    /// A closed case with one signed document.
    /// </summary>
    /// <param name="index">The index of the case.</param>
    /// <returns>The case and the document.</returns>
    private async Task<(Guid CaseFile, Guid Document)> ClosedAsync(string index = "01-05")
    {
        var id = await OpenCaseAsync(Details(index));
        var document = await SignedAsync();
        await FileAsync(document, id);
        await CloseAsync(id);
        return (id, document);
    }

    /// <summary>
    /// One round of the stamping.
    /// </summary>
    /// <returns>The late renewals and the damaged files.</returns>
    private Task<(int Overdue, int Damaged)> StampAsync() => Member(Keeper).Get<EvidenceStamper>().RunAsync(Token);

    /// <summary>
    /// Reads the state of a record.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <returns>The state.</returns>
    private async Task<CaseEvidenceDto> StateAsync(Guid id) => (await Member(Keeper).SendAsync(new GetCaseEvidenceQuery(id))).Ok();

    /// <summary>
    /// Verifies a record.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <returns>The outcome.</returns>
    private async Task<CaseEvidenceCheckDto> VerifyAsync(Guid id) => (await Member(Keeper).SendAsync(new VerifyCaseEvidenceCommand(id))).Ok();

    /// <summary>
    /// Runs a round a day later that must keep nothing.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="expected">The reason.</param>
    /// <returns>A task.</returns>
    private async Task RefusedAsync(Guid id, EvidenceFailure expected)
    {
        Pass(TimeSpan.FromDays(1));
        _ = await StampAsync();
        var state = await StateAsync(id);
        Assert.Equal((expected, null), (state.Failure, state.FirstStampedAt));
        Assert.False(await Dated.CaseEvidence.AnyAsync(static e => e.Record != null, Token));
    }
}
