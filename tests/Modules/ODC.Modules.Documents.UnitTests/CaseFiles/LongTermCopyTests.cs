using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.DownloadLongTermCopy;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Preservation.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The long-term copies of the signed files of closed cases: when they are made and renewed, what happens when something fails or is
/// damaged, who may read them, and what becomes of a copy with its document.
/// </summary>
public sealed class LongTermCopyTests : CaseFileTestBase, IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The host of the authority.
    /// </summary>
    private const string Host = "tsa.example.com";

    /// <summary>
    /// The advisory lock of the work.
    /// </summary>
    private const long LockKey = 0x4F44_435F_434F_5059;

    /// <summary>
    /// The provider of every certificate.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The server's limits of PDF checks.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The server's limits of XML checks.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// The server of the time-stamping authority.
    /// </summary>
    private readonly ScriptedStampAuthority _server;

    /// <summary>
    /// The validation data.
    /// </summary>
    private readonly ScriptedEvidence _evidence;

    /// <summary>
    /// The storage, with something happening while a file is read.
    /// </summary>
    private readonly MeanwhileStorage _storage;

    /// <summary>
    /// Initializes a new instance of the <see cref="LongTermCopyTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public LongTermCopyTests(PostgresDatabase database)
        : base(database)
    {
        _server = new ScriptedStampAuthority(World.Clock) { Service = TimeStamps.Service(_authority, World.Clock.Now) };
        _evidence = new ScriptedEvidence(_authority.Root);
        _storage = new MeanwhileStorage(World.Files);
        var verifier = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
        World.Inspector.Inner = verifier;
        World.Signing.AllowedHosts = [Host];
        World.Preservation.AuthorityUrl = $"http://{Host}/tsp";
        World.LongTermCopies.Enabled = true;
        World.Configure = services =>
        {
            services.AddSingleton<IWebHostEnvironment>(new WebEnvironment(Path.GetTempPath()));
            services.AddSingleton<IHttpClientFactory>(_server);
            services.AddSingleton(_authority.Trust);
            services.AddSingleton<IValidationDataSource>(_evidence);
            services.AddSingleton<ICadesCopyVerifier>(verifier);
            services.AddSingleton<IXadesCopyVerifier>(verifier);
            services.AddSingleton<INationalSignatures>(new NoNationalLibrary());
            services.AddSingleton(_xml);
            services.AddSingleton<IFileStorage>(_storage);
        };
    }

    [Fact]
    public async Task A_signature_of_a_closed_case_gets_a_copy_beside_the_untouched_original()
    {
        var caseFile = await OpenCaseAsync(Details(kind: CaseRetentionKind.Permanent, years: null));
        var document = await SignedPdfAsync();
        await FileAsync(document, caseFile);
        Assert.Equal(0, await RunAsync());
        Assert.Empty(_server.Asked);
        Assert.Equal(LongTermCopyAbsence.CaseNotClosed, (await StateAsync(document)).Absence);

        await CloseAsync(caseFile);
        Assert.Equal(LongTermCopyAbsence.Pending, (await StateAsync(document)).Absence);
        var before = await OriginalAsync(document);
        _ = await RunAsync();
        _ = await RunAsync();

        Assert.Single(_server.Asked);
        var original = await OriginalAsync(document);
        Assert.Equal(before, original);
        var state = await StateAsync(document);
        var copy = Assert.Single(state.Copies);
        Assert.Null(state.Absence);
        Assert.Equal((1, true, null), (copy.StampCount, copy.IsAvailable, copy.Failure));
        Assert.Equal((World.Clock.Now, new DateTimeOffset(_server.Service.NotAfter)), (copy.LastStampedAt, copy.VerifiableUntil));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(original)), copy.OriginalSha256);
        Assert.NotNull((await RowAsync(document)).PendingValidationData);
        Assert.Single(World.Audit.Actions(), AuditActions.LongTermCopyCreated);

        var file = (await Member(Keeper).SendAsync(new GetLongTermCopyFileQuery(document, copy.SignatureId))).Ok();
        Assert.Contains("-long-term", file.FileName, StringComparison.Ordinal);
        using var content = new MemoryStream();
        await file.Content.CopyToAsync(content, Token);
        Assert.Equal(copy.Sha256, Convert.ToHexStringLower(SHA256.HashData(content.ToArray())));
        Assert.True(content.ToArray().AsSpan(0, original.Length).SequenceEqual(original));
    }

    [Fact]
    public async Task A_copy_is_renewed_in_time_and_only_the_version_before_is_kept()
    {
        var (_, document) = await ClosedAsync();
        _ = await RunAsync();
        var first = await RowAsync(document);

        World.Clock.Now = first.RenewAt!.Value.AddMinutes(-1);
        _ = await RunAsync();
        Assert.Single(_server.Asked);

        await RenewAsync(document);
        var second = await RowAsync(document);
        Assert.Equal((2, first.StorageKey), (second.StampCount, second.PreviousStorageKey));

        await RenewAsync(document);
        var third = await RowAsync(document);
        Assert.Equal((3, second.StorageKey), (third.StampCount, third.PreviousStorageKey));
        Assert.Contains(first.StorageKey!, World.Files.Deleted);
        Assert.Equal([1, 2, 3], await Dated.LongTermCopyStamps.OrderBy(static s => s.Number).Select(static s => s.Number).ToListAsync(Token));
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.LongTermCopyRenewed));
    }

    [Fact]
    public async Task A_silent_authority_is_asked_again_after_a_pause()
    {
        var (_, document) = await ClosedAsync();
        _server.Status = HttpStatusCode.ServiceUnavailable;
        _ = await RunAsync();
        Assert.Equal(LongTermCopyFailure.AuthorityUnavailable, Assert.Single((await StateAsync(document)).Copies).Failure);
        Assert.DoesNotContain(AuditActions.LongTermCopyFailed, World.Audit.Actions());

        _server.Status = HttpStatusCode.OK;
        _ = await RunAsync();
        Assert.Equal(0, (await RowAsync(document)).StampCount);

        Pass(LongTermCopy.FirstPause);
        _ = await RunAsync();
        Assert.Equal((1, null), ((await RowAsync(document)).StampCount, (await RowAsync(document)).Failure));
    }

    [Theory]
    [InlineData((int)CertificateTrustResult.Revoked, LongTermCopyFailure.CertificateRevoked)]
    [InlineData((int)CertificateTrustResult.RevocationUnknown, LongTermCopyFailure.StatusUnknown)]
    public async Task Without_an_answer_that_the_certificates_stand_nothing_is_stamped(int result, LongTermCopyFailure expected)
    {
        var (_, document) = await ClosedAsync();
        _evidence.Result = (CertificateTrustResult)result;

        _ = await RunAsync();

        Assert.Empty(_server.Asked);
        Assert.Equal((expected, null), ((await RowAsync(document)).Failure, (await RowAsync(document)).StorageKey));
        Assert.Single(World.Audit.Actions(), AuditActions.LongTermCopyFailed);
    }

    [Fact]
    public async Task A_damaged_copy_is_made_again_of_the_version_before_or_of_the_original()
    {
        var (_, document) = await ClosedAsync();
        _ = await RunAsync();
        await RenewAsync(document);
        var row = await RowAsync(document);

        // The regular check of the kept files finds it long before the renewal.
        World.Files.Stored[row.StorageKey!] = "інший вміст"u8.ToArray();
        await Member(Keeper).Get<DocumentIntegrity>().CheckAsync(document, Token);
        Assert.False(Assert.Single((await StateAsync(document)).Copies).IsAvailable);
        _ = await RunAsync();
        var again = await RowAsync(document);
        Assert.Equal((2, row.PreviousStorageKey, null), (again.StampCount, again.PreviousStorageKey, again.DamagedAt));
        Assert.Single(World.Audit.Actions(), AuditActions.LongTermCopyDamaged);

        World.Files.Stored.Remove(again.StorageKey!);
        World.Files.Stored.Remove(again.PreviousStorageKey!);
        World.Clock.Now = again.RenewAt!.Value;
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await RunAsync();
        var last = await RowAsync(document);
        Assert.Equal((1, null, null), (last.StampCount, last.PreviousStorageKey, last.Failure));
    }

    [Fact]
    public async Task A_damaged_original_is_never_extended()
    {
        var (_, document) = await ClosedAsync();
        World.Files.Stored[await SignatureKeyAsync(document)] = "інший вміст"u8.ToArray();

        _ = await RunAsync();

        Assert.Empty(_server.Asked);
        Assert.Equal(LongTermCopyFailure.OriginalDamaged, (await RowAsync(document)).Failure);
        Assert.Contains(AuditActions.DocumentIntegrityFailed, World.Audit.Actions());
    }

    [Fact]
    public async Task A_copy_whose_last_certificate_ended_is_never_stamped_silently()
    {
        var (_, document) = await ClosedAsync();
        _ = await RunAsync();
        World.Clock.Now = new DateTimeOffset(_server.Service.NotAfter.ToUniversalTime()).AddDays(1);
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);

        _ = await RunAsync();

        Assert.Equal((LongTermCopyFailure.Lapsed, 1), ((await RowAsync(document)).Failure, (await RowAsync(document)).StampCount));
        Assert.Single(World.Audit.Actions(), AuditActions.LongTermCopyLapsed);
    }

    [Fact]
    public async Task One_server_works_at_a_time()
    {
        var (_, document) = await ClosedAsync();
        await using var other = World.OpenContext();
        await other.Database.OpenConnectionAsync(Token);
        _ = await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_lock({LockKey})", Token);

        _ = await RunAsync();
        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));

        _ = await other.Database.ExecuteSqlAsync($"SELECT pg_advisory_unlock({LockKey})", Token);
        _ = await RunAsync();
        Assert.Equal(1, (await RowAsync(document)).StampCount);
    }

    [Fact]
    public async Task A_file_whose_signature_changed_meanwhile_is_thrown_away()
    {
        var (_, document) = await ClosedAsync();
        var openings = 0;
        _storage.BeforeOpening = async () =>
        {
            // The original is read first, then the new version is read back.
            if (++openings == 2)
            {
                await using var other = World.OpenContext();
                _ = await other.Database.ExecuteSqlAsync($"UPDATE document_signatures SET file_sha256 = {new string('0', 64)} WHERE document_id = {document}", Token);
            }
        };

        _ = await RunAsync();

        Assert.Single(_server.Asked);
        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));
        Assert.Single(World.Files.Deleted);
    }

    [Fact]
    public async Task The_sweep_knows_both_versions_and_not_the_file_of_a_work_cut_off()
    {
        var (_, document) = await ClosedAsync();
        _ = await RunAsync();
        await RenewAsync(document);
        var row = await RowAsync(document);
        var orphan = (await World.Files.SaveAsync(new MemoryStream([1]), DocumentFiles.SignatureCategory, 1, Token)).StorageKey;

        var named = await new DocumentFileReferences().FindAsync(Dated, [row.StorageKey!, row.PreviousStorageKey!, orphan], Token);

        Assert.True(named.SetEquals([row.StorageKey!, row.PreviousStorageKey!]));
    }

    [Fact]
    public async Task A_case_of_an_approved_act_is_left_alone_until_a_hold_stops_the_act()
    {
        var (caseFile, document) = await ClosedAsync(Details());
        PassRetention();
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        await ApproveAsync(await PrepareAsync(caseFile));

        _ = await RunAsync();
        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));
        Assert.Equal(LongTermCopyAbsence.CaseInDestruction, (await StateAsync(document)).Absence);

        Assert.True((await Member(Head).SendAsync(new PlaceCaseFileHoldCommand(caseFile, "Перевірка"))).IsSuccess);
        _ = await RunAsync();
        Assert.Equal(1, (await RowAsync(document)).StampCount);
    }

    [Fact]
    public async Task An_act_nobody_approves_or_carries_out_stops_no_copy()
    {
        // Review R5-E06: an act has no time to be approved in, so a forgotten one let the copies of its cases lapse.
        var (waiting, first) = await ClosedAsync(Details());
        var (approved, second) = await ClosedAsync(Details("01-06"));
        PassRetention();
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await PrepareAsync(waiting);
        await ApproveAsync(await PrepareAsync(approved));

        _ = await RunAsync();
        Assert.Equal(1, (await RowAsync(first)).StampCount);
        Assert.False(await Dated.LongTermCopies.AnyAsync(c => c.DocumentId == second, Token));

        // The time to carry the approved one out is over.
        Pass(TimeSpan.FromDays(DestructionAct.ExecutionDays) + TimeSpan.FromMinutes(1));
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await RunAsync();
        Assert.Equal(1, (await RowAsync(second)).StampCount);
    }

    [Fact]
    public async Task A_copy_is_destroyed_with_its_document()
    {
        var (caseFile, document) = await ClosedAsync(Details());
        _ = await RunAsync();
        await RenewAsync(document);
        var row = await RowAsync(document);
        PassRetention();

        _ = await BeginAsync(caseFile);
        Assert.Equal(1, await DestroyAsync());

        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));
        Assert.False(await Dated.LongTermCopyStamps.AnyAsync(Token));
        Assert.DoesNotContain(row.StorageKey!, World.Files.Stored.Keys);
        Assert.DoesNotContain(row.PreviousStorageKey!, World.Files.Stored.Keys);
    }

    [Fact]
    public async Task The_evidence_record_leaves_copies_out_and_the_archive_package_holds_them()
    {
        var (id, document) = await ClosedAsync();
        _ = await RunAsync();
        var row = await RowAsync(document);

        // A copy changes at every renewal, while the record covers what stays as it was.
        var (files, _) = await Member(Keeper).Get<EvidenceFiles>().ListAsync(await CaseAsync(id), Token);
        Assert.DoesNotContain(files, f => f.StorageKey == row.StorageKey);

        await using var content = (await Member(Keeper).SendAsync(new ExportCaseArchiveQuery(id))).Ok().Content;
        await using var zip = new ZipArchive(content, ZipArchiveMode.Read);
        Assert.Contains(zip.Entries, static e => e.FullName.EndsWith("/long-term/copies.json", StringComparison.Ordinal));
        Assert.Contains(zip.Entries, e => e.FullName.Contains("/long-term/01_", StringComparison.Ordinal) && e.Length == row.Size);
    }

    [Fact]
    public async Task Only_whoever_sees_the_document_reads_its_copy()
    {
        var (_, document) = await ClosedAsync();
        _ = await RunAsync();
        var signature = (await RowAsync(document)).SignatureId;

        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetLongTermCopiesQuery(document))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(World.ReaderA).SendAsync(new GetLongTermCopyFileQuery(document, signature))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new GetLongTermCopyFileQuery(document, Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new GetLongTermCopyFileQuery(Guid.NewGuid(), signature))).Failure());
    }

    [Fact]
    public async Task Late_and_damaged_copies_are_counted_for_the_readiness()
    {
        var (_, document) = await ClosedAsync();
        Assert.Equal(0, await RunAsync());
        var renewAt = (await RowAsync(document)).RenewAt!.Value;
        _server.Status = HttpStatusCode.ServiceUnavailable;

        World.Clock.Now = renewAt.AddDays(World.Preservation.OverdueAfterDays);
        Assert.Equal(0, await RunAsync());
        Pass(TimeSpan.FromDays(1));
        Assert.Equal(1, await RunAsync());
    }

    [Fact]
    public async Task The_time_stamps_of_a_day_are_limited()
    {
        World.LongTermCopies.StampsPerDay = 1;
        var caseFile = await OpenCaseAsync(Details(kind: CaseRetentionKind.Permanent, years: null));
        await FileAsync(await SignedPdfAsync(), caseFile);
        await FileAsync(await SignedPdfAsync(), caseFile);
        await CloseAsync(caseFile);

        _ = await RunAsync();
        _ = await RunAsync();
        Assert.Single(_server.Asked);

        Pass(TimeSpan.FromDays(1));
        _ = await RunAsync();
        Assert.Equal(2, _server.Asked.Count);
    }

    [Fact]
    public async Task A_CAdES_file_of_two_signers_takes_a_time_stamp_for_each()
    {
        var document = await ClosedCadesAsync(1);
        _ = await RunAsync();
        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));

        World.LongTermCopies.Formats = "PAdES,CAdES";
        _ = await RunAsync();

        Assert.Equal(2, _server.Asked.Count);
        var copy = Assert.Single((await StateAsync(document)).Copies);
        Assert.Equal((2, true, null), (copy.StampCount, copy.IsAvailable, copy.Failure));
        var file = (await Member(Keeper).SendAsync(new GetLongTermCopyFileQuery(document, copy.SignatureId))).Ok();
        await file.Content.DisposeAsync();
        Assert.EndsWith("-long-term.p7s", file.FileName, StringComparison.Ordinal);

        await RenewAsync(document);
        var row = await RowAsync(document);
        Assert.Equal((4, null), (row.StampCount, row.Failure));
        var stamps = await Dated.LongTermCopyStamps.AsNoTracking().OrderBy(static s => s.Number).ToListAsync(Token);
        Assert.Equal([1, 2, 3, 4], stamps.Select(static s => s.Number));
        Assert.Equal((stamps[0].SourceSha256, stamps[0].ResultSha256), (stamps[1].SourceSha256, stamps[1].ResultSha256));
        Assert.Equal((stamps[0].ResultSha256, row.Sha256), (stamps[2].SourceSha256, stamps[3].ResultSha256));
        Assert.Single(World.Audit.Actions(), AuditActions.LongTermCopyRenewed);
    }

    [Theory]
    [InlineData(SignatureFormat.XAdES, "B-B", 1, "-long-term.xml")]
    [InlineData(SignatureFormat.AsicS, "B-B", 1, "-long-term.asics")]
    [InlineData(SignatureFormat.AsicS, "BES", 2, "-long-term.asics")]
    [InlineData(SignatureFormat.AsicE, "B-B", 2, "-long-term.asice")]
    public async Task An_XML_file_and_a_container_get_a_time_stamp_for_every_signature(SignatureFormat format, string level, int signers, string ending)
    {
        World.LongTermCopies.Formats = "XAdES,AsicS,AsicE";
        var document = await ClosedAsync(1, format, level, (content, first, second) => Signed(format, level, content, [.. new[] { first, second }.Take(signers)]));

        _ = await RunAsync();

        Assert.Equal(signers, _server.Asked.Count);
        var copy = Assert.Single((await StateAsync(document)).Copies);
        Assert.Equal((format, signers, true, null), (copy.Format, copy.StampCount, copy.IsAvailable, copy.Failure));
        var file = (await Member(Keeper).SendAsync(new GetLongTermCopyFileQuery(document, copy.SignatureId))).Ok();
        await file.Content.DisposeAsync();
        Assert.EndsWith(ending, file.FileName, StringComparison.Ordinal);

        await RenewAsync(document);
        var row = await RowAsync(document);
        Assert.Equal((2 * signers, null), (row.StampCount, row.Failure));
    }

    [Fact]
    public async Task An_ASiC_E_container_with_CAdES_inside_gets_no_copy_and_says_so()
    {
        World.LongTermCopies.Formats = "PAdES,CAdES,XAdES,AsicS,AsicE";
        var document = await ClosedAsync(1, SignatureFormat.AsicE, "BES", static (content, first, _) => Signed(SignatureFormat.AsicE, "BES", content, first));

        _ = await RunAsync();

        Assert.Empty(_server.Asked);
        Assert.False(await Dated.LongTermCopies.AnyAsync(Token));
        Assert.Equal(LongTermCopyAbsence.FormatNotSupported, (await StateAsync(document)).Absence);
    }

    [Fact]
    public async Task The_limit_of_a_day_counts_the_time_stamps_and_not_the_files()
    {
        World.LongTermCopies.Formats = "CAdES";
        World.LongTermCopies.StampsPerDay = 3;
        _ = await ClosedCadesAsync(2);

        _ = await RunAsync();
        _ = await RunAsync();

        // One is left, the second file needs two: it waits, which is no failure.
        Assert.Equal(2, _server.Asked.Count);
        Assert.Single(await Dated.LongTermCopies.AsNoTracking().ToListAsync(Token));

        Pass(TimeSpan.FromDays(1));
        _ = await RunAsync();
        Assert.Equal(4, _server.Asked.Count);
        Assert.All(await Dated.LongTermCopies.AsNoTracking().ToListAsync(Token), static c => Assert.Equal((2, null), (c.StampCount, c.Failure)));
    }

    [Fact]
    public async Task A_file_with_more_signers_than_time_stamps_a_day_is_told_of()
    {
        World.LongTermCopies.Formats = "CAdES";
        World.LongTermCopies.StampsPerDay = 1;
        var document = await ClosedCadesAsync(1);

        _ = await RunAsync();

        Assert.Empty(_server.Asked);
        Assert.Equal(LongTermCopyFailure.LimitReached, (await RowAsync(document)).Failure);
    }

    [Fact]
    public async Task A_detached_signature_without_its_document_is_never_extended()
    {
        World.LongTermCopies.Formats = "CAdES";
        var document = await ClosedCadesAsync(1);
        World.Files.Stored[await KeyAsync(document)] = "інший вміст"u8.ToArray();

        _ = await RunAsync();

        Assert.Empty(_server.Asked);
        Assert.Equal(LongTermCopyFailure.OriginalDamaged, (await RowAsync(document)).Failure);
        Assert.Contains(AuditActions.DocumentIntegrityFailed, World.Audit.Actions());
    }

    [Fact]
    public void Copies_are_off_by_default_and_need_an_authority_and_a_supported_format()
    {
        Assert.Equal((false, "PAdES", 500, 20), (new LongTermCopyOptions().Enabled, new LongTermCopyOptions().Formats, new LongTermCopyOptions().StampsPerDay, new LongTermCopyOptions().BatchSize));
        var with = new LongTermCopySettings(Options.Create(new PreservationOptions { AuthorityUrl = $"http://{Host}/tsp" }));
        var without = new LongTermCopySettings(Options.Create(new PreservationOptions()));

        Assert.True(without.Validate(null, new LongTermCopyOptions()).Succeeded);
        Assert.True(without.Validate(null, new LongTermCopyOptions { Enabled = true }).Failed);
        Assert.True(with.Validate(null, new LongTermCopyOptions { Enabled = true }).Succeeded);
        Assert.True(with.Validate(null, new LongTermCopyOptions { Enabled = true, Formats = "PAdES, CAdES" }).Succeeded);
        Assert.True(with.Validate(null, new LongTermCopyOptions { Enabled = true, Formats = "XAdES, AsicS, AsicE" }).Succeeded);
        Assert.True(with.Validate(null, new LongTermCopyOptions { Enabled = true, Formats = "PAdES, JAdES" }).Failed);
        Assert.True(with.Validate(null, new LongTermCopyOptions { Enabled = true, Formats = string.Empty }).Failed);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        _server.Service.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>
    /// A signature file of a format, as another program would make it.
    /// </summary>
    /// <param name="format">XAdES or an ASiC container.</param>
    /// <param name="level">The level, which tells what the container holds.</param>
    /// <param name="content">The document.</param>
    /// <param name="signers">The certificates of the signers with their keys.</param>
    /// <returns>The file.</returns>
    private static byte[] Signed(SignatureFormat format, string level, byte[] content, params X509Certificate2[] signers)
    {
        var at = DocumentWorld.Start.AddMinutes(-1);
        if (format == SignatureFormat.XAdES)
        {
            return XadesFixture.File(XadesFixture.Signature(signers[0], [("наказ.txt", content)], new XadesOptions { SigningTime = at }));
        }

        return SignatureChain.InsideOf(level) == SignatureFormat.CAdES
            ? SignedElsewhere.Asic("наказ.txt", content, SignedElsewhere.Cades(content, detached: true, signers))
            : SignedElsewhere.XmlAsic(format, content, at, signers);
    }

    /// <summary>
    /// One round of the work.
    /// </summary>
    /// <returns>The late and damaged copies.</returns>
    private Task<int> RunAsync() => Member(Keeper).Get<LongTermCopyStamper>().RunAsync(Token);

    /// <summary>
    /// Renews the copy of a document at its time.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>A task.</returns>
    private async Task RenewAsync(Guid document)
    {
        World.Clock.Now = (await RowAsync(document)).RenewAt!.Value;
        _server.Service = TimeStamps.Service(_authority, World.Clock.Now);
        _ = await RunAsync();
    }

    /// <summary>
    /// A closed case with one signed PDF.
    /// </summary>
    /// <param name="details">The case (kept for ever by default).</param>
    /// <returns>The case and the document.</returns>
    private async Task<(Guid CaseFile, Guid Document)> ClosedAsync(CaseFileDetails? details = null)
    {
        var caseFile = await OpenCaseAsync(details ?? Details(kind: CaseRetentionKind.Permanent, years: null));
        var document = await SignedPdfAsync();
        await FileAsync(document, caseFile);
        await CloseAsync(caseFile);
        return (caseFile, document);
    }

    /// <summary>
    /// A signed document whose signature is a real PAdES file: the scripted verifier of the world signs no PDF, so the row is changed.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> SignedPdfAsync()
    {
        var now = World.Clock.Now;
        using var signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), now.AddYears(-1), now.AddYears(1));

        // The authority of the signature's stamp outlives every renewal of the tests, so the original can always be extended.
        using var service = _authority.Issue(
            new X500DistinguishedName("CN=Служба позначок часу підписів"),
            now.AddYears(-1),
            now.AddYears(8),
            usage: X509KeyUsageFlags.DigitalSignature,
            qualified: false,
            extensions: [new X509EnhancedKeyUsageExtension(new OidCollection { new Oid(TimeStamps.TimeStamping) }, critical: true)]);
        var pdf = SignedPdfs.Sign(signer, service, now.AddHours(-1));
        var document = await SignedAsync();
        World.Files.Stored[await SignatureKeyAsync(document)] = pdf;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(pdf));
        _ = await Dated.Database.ExecuteSqlAsync(
            $"UPDATE document_signatures SET format = 'PAdES', level = 'B-T', file_size = {pdf.LongLength}, file_sha256 = {sha256} WHERE document_id = {document}",
            Token);
        return document;
    }

    /// <summary>
    /// A closed case with documents whose signatures are real detached CAdES files of two signers each.
    /// </summary>
    /// <param name="count">How many documents.</param>
    /// <returns>The last document.</returns>
    private Task<Guid> ClosedCadesAsync(int count)
        => ClosedAsync(count, SignatureFormat.CAdES, "BES", static (content, first, second) => SignedElsewhere.Cades(content, detached: true, first, second));

    /// <summary>
    /// A closed case with documents whose signature files are real ones.
    /// </summary>
    /// <param name="count">How many documents.</param>
    /// <param name="format">The format of the signatures.</param>
    /// <param name="level">Their level.</param>
    /// <param name="sign">Makes the signature file of a document with the certificates of two people.</param>
    /// <returns>The last document.</returns>
    private async Task<Guid> ClosedAsync(int count, SignatureFormat format, string level, Func<byte[], X509Certificate2, X509Certificate2, byte[]> sign)
    {
        _evidence.Answer = certificate => StatusFixture.Response(StatusFixture.Basic(_authority, _authority.Root, certificate, World.Clock.Now));
        var now = World.Clock.Now;
        using var first = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), now.AddYears(-1), now.AddYears(1));
        using var second = _authority.Issue(TestAuthority.Person("Косач", "Лариса Петрівна", "3000011113"), now.AddYears(-1), now.AddYears(1));
        var caseFile = await OpenCaseAsync(Details(kind: CaseRetentionKind.Permanent, years: null));
        var document = Guid.Empty;
        for (var i = 0; i < count; i++)
        {
            document = await SignedAsync();
            var content = World.Files.Stored[await KeyAsync(document)];
            var signature = sign(content, first, second);
            World.Files.Stored[await SignatureKeyAsync(document)] = signature;
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(signature));
            _ = await Dated.Database.ExecuteSqlAsync(
                $"UPDATE document_signatures SET format = {format.ToString()}, level = {level}, file_size = {signature.LongLength}, file_sha256 = {sha256} WHERE document_id = {document}",
                Token);
            await FileAsync(document, caseFile);
        }

        await CloseAsync(caseFile);
        return document;
    }

    /// <summary>
    /// The key of the signature file of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The key.</returns>
    private Task<string> SignatureKeyAsync(Guid document)
        => Dated.DocumentSignatures.AsNoTracking().Where(s => s.DocumentId == document).Select(static s => s.File.StorageKey).SingleAsync(Token);

    /// <summary>
    /// The signature file of a document as it is stored.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The content.</returns>
    private async Task<byte[]> OriginalAsync(Guid document) => World.Files.Stored[await SignatureKeyAsync(document)];

    /// <summary>
    /// The row of the copy of a document.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The row.</returns>
    private Task<LongTermCopy> RowAsync(Guid document) => Dated.LongTermCopies.AsNoTracking().SingleAsync(c => c.DocumentId == document, Token);

    /// <summary>
    /// What the card says of the copies.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The state.</returns>
    private async Task<DocumentLongTermCopiesDto> StateAsync(Guid document) => (await Member(Keeper).SendAsync(new GetLongTermCopiesQuery(document))).Ok();
}
