using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;
using ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanEtsiReport;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadEuropeanPdfReport;
using ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Validation;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The check of imported signatures by the trusted lists of the EU: whom it is asked about, what is kept of it and who reads it, and
/// that neither its absence nor its failure changes an import or the cabinet's own verdict.
/// </summary>
public sealed class EuropeanCheckTests : DocumentTestBase, IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The authority of the trust list.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// An authority the trust list does not name.
    /// </summary>
    private readonly TestAuthority _stranger = new("QTSP of another country");

    /// <summary>
    /// The structure checks of signed PDFs.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// A signer the trust list leads to.
    /// </summary>
    private readonly X509Certificate2 _known;

    /// <summary>
    /// A signer of the other authority.
    /// </summary>
    private readonly X509Certificate2 _foreign;

    /// <summary>
    /// Initializes a new instance of the <see cref="EuropeanCheckTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public EuropeanCheckTests(PostgresDatabase database)
        : base(database)
    {
        _known = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DocumentWorld.Start.AddYears(-1), DocumentWorld.Start.AddDays(30));
        _foreign = _stranger.Issue(TestAuthority.Person("Example", "Maria"), DocumentWorld.Start.AddYears(-1), DocumentWorld.Start.AddDays(30));
        World.Inspector.Inner = new DocumentSignatureVerifier(_authority.Trust, new NoNationalLibrary(), _pdf, _xml);
    }

    /// <summary>
    /// Gets the cancellation token of the running test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Closes the keys, the checks and the world.
    /// </summary>
    /// <returns>A task.</returns>
    public ValueTask DisposeAsync()
    {
        _known.Dispose();
        _foreign.Dispose();
        _authority.Dispose();
        _stranger.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task The_conclusion_and_both_reports_are_kept_beside_the_verdict_of_the_cabinet()
    {
        var (signed, digest) = Signature(_foreign);
        Answers("first", digest);

        var id = await ImportedAsync(signed);

        var import = await ReadAsync(id);
        var signature = Assert.Single(import.Signatures);
        Assert.Equal((ImportVerdict.Indeterminate, ImportReason.UnknownIssuer), (signature.Verdict, signature.Reason));
        Assert.Equal(
            new EuropeanCheckDto(EuropeanCheckState.Made, "TOTAL_PASSED", null, "QESig", "CAdES-BASELINE-B", DocumentWorld.Start.AddDays(-1), ImportTimeSource.SignatureAttribute),
            signature.European);
        Assert.Equal((DocumentWorld.Start, DocumentWorld.Start.AddHours(-1)), (import.EuropeanReports!.MadeAt, import.EuropeanReports.ListsAt));
        var (asked, original, limit) = Assert.Single(World.European.Asked);
        Assert.Equal(signed, asked);
        Assert.Empty(original);
        Assert.Equal(TimeSpan.FromSeconds(new EuropeanValidationOptions().TimeoutSeconds), limit);

        var session = World.As(World.RegistrarA);
        Assert.Equal("<ValidationReport>first</ValidationReport>", await TextAsync(await session.SendAsync(new DownloadEuropeanEtsiReportQuery(id))));
        Assert.Equal("%PDF-1.4 first", await TextAsync(await session.SendAsync(new DownloadEuropeanPdfReportQuery(id))));
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.DocumentDownloaded));

        // Whoever does not see the document learns nothing of the reports either.
        var stranger = World.As(World.ReaderA);
        Assert.Equal(ErrorType.NotFound, (await stranger.SendAsync(new DownloadEuropeanEtsiReportQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await stranger.SendAsync(new DownloadEuropeanPdfReportQuery(id))).Failure());
    }

    [Fact]
    public async Task A_separate_signature_is_sent_with_its_original()
    {
        var original = Encoding.UTF8.GetBytes("Contract no. 7");
        var (signed, digest) = Signature(_foreign, original, detached: true);
        Answers("detached", digest);

        await ImportedAsync(("contract.txt", original), ("contract.txt.p7s", signed));

        var asked = Assert.Single(World.European.Asked);
        Assert.Equal(signed, asked.Signed);
        Assert.Equal(original, asked.Original);
    }

    [Fact]
    public async Task A_signature_the_trust_list_leads_to_is_never_sent()
    {
        var (signed, digest) = Signature(_known);
        Answers("never", digest);

        var import = await ReadAsync(await ImportedAsync(signed));

        Assert.Empty(World.European.Asked);
        Assert.Null(Assert.Single(import.Signatures).European);
        Assert.Null(import.EuropeanReports);
    }

    [Fact]
    public async Task A_trial_sends_nothing()
    {
        var (signed, digest) = Signature(_foreign);
        Answers("trial", digest);

        var report = (await SendAsync(commit: false, ("contract.p7s", signed))).Ok();

        Assert.Null(Assert.Single(Assert.Single(report.Files).Signatures).European);
        Assert.Empty(World.European.Asked);
        Assert.Empty(World.Files.Stored);
    }

    [Theory]
    [InlineData(false, EuropeanValidationResult.Unavailable)]
    [InlineData(true, EuropeanValidationResult.Unavailable)]
    [InlineData(true, EuropeanValidationResult.Busy)]
    [InlineData(true, EuropeanValidationResult.Refused)]
    public async Task Without_an_answer_the_document_is_imported_and_says_so(bool isConfigured, EuropeanValidationResult result)
    {
        World.European.IsConfigured = isConfigured;
        World.European.Answer = new EuropeanValidationAnswer(result);

        var id = await ImportedAsync(Signature(_foreign).Signed);

        var import = await ReadAsync(id);
        Assert.Equal(new EuropeanCheckDto(EuropeanCheckState.NotMade, null, null, null, null, null, null), Assert.Single(import.Signatures).European);
        Assert.Null(import.EuropeanReports);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.RegistrarA).SendAsync(new DownloadEuropeanPdfReportQuery(id))).Failure());
        Assert.Equal(isConfigured ? 1 : 0, World.European.Asked.Count);
    }

    [Fact]
    public async Task An_answer_about_another_signature_is_no_check()
    {
        Answers("other", new string('0', 64));

        var import = await ReadAsync(await ImportedAsync(Signature(_foreign).Signed));

        Assert.Equal(EuropeanCheckState.NotMade, Assert.Single(import.Signatures).European!.State);
        Assert.Null(import.EuropeanReports);
    }

    [Fact]
    public async Task A_busy_service_is_asked_about_every_file_and_one_that_is_down_once()
    {
        World.European.IsConfigured = true;
        World.European.Answer = new EuropeanValidationAnswer(EuropeanValidationResult.Busy);
        await ImportedAsync(("a.p7s", Signature(_foreign, "a"u8.ToArray()).Signed), ("b.p7s", Signature(_foreign, "b"u8.ToArray()).Signed));
        Assert.Equal(2, World.European.Asked.Count);

        World.European.Asked.Clear();
        World.European.Answer = new EuropeanValidationAnswer(EuropeanValidationResult.Unavailable);
        await ImportedAsync(("c.p7s", Signature(_foreign, "c"u8.ToArray()).Signed), ("d.p7s", Signature(_foreign, "d"u8.ToArray()).Signed));
        Assert.Single(World.European.Asked);
    }

    [Fact]
    public async Task Another_check_replaces_the_reports_and_one_that_fails_keeps_them()
    {
        var (signed, digest) = Signature(_foreign);
        Answers("first", digest);
        var id = await ImportedAsync(signed);
        var first = await KeysAsync();

        World.European.Answer = new EuropeanValidationAnswer(EuropeanValidationResult.Unavailable);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new RecheckImportCommand(id))).IsSuccess);
        Assert.Equal(first, await KeysAsync());
        Assert.Equal("TOTAL_PASSED", Assert.Single((await ReadAsync(id)).Signatures).European!.Indication);

        // A request of its own, as in production: within one request a service that was down is not asked again.
        Answers("second", digest);
        await using var later = World.OpenContext();
        Assert.True((await World.As(World.RegistrarA, later).SendAsync(new RecheckImportCommand(id))).IsSuccess);
        var second = await KeysAsync();
        Assert.Equal(2, second.Count);
        Assert.Empty(first.Intersect(second));
        Assert.All(first, key => Assert.DoesNotContain(key, World.Files.Stored.Keys));
        Assert.Equal("%PDF-1.4 second", await TextAsync(await World.As(World.RegistrarA).SendAsync(new DownloadEuropeanPdfReportQuery(id))));
    }

    [Fact]
    public async Task Reports_made_by_a_later_check_are_added()
    {
        var (signed, digest) = Signature(_foreign);
        var id = await ImportedAsync(signed);
        Assert.Empty(await KeysAsync());

        Answers("later", digest);
        Assert.True((await World.As(World.RegistrarA).SendAsync(new RecheckImportCommand(id))).IsSuccess);

        Assert.Equal(2, (await KeysAsync()).Count);
        Assert.Equal(EuropeanCheckState.Made, Assert.Single((await ReadAsync(id)).Signatures).European!.State);
    }

    [Fact]
    public async Task The_kept_reports_are_files_in_use()
    {
        var (signed, digest) = Signature(_foreign);
        Answers("used", digest);
        await ImportedAsync(signed);
        var keys = await KeysAsync();

        await World.As(World.RegistrarA).Get<DocumentFiles>().DeleteUnnamedAsync(keys);

        Assert.All(keys, key => Assert.Contains(key, World.Files.Stored.Keys));
    }

    /// <summary>
    /// The text of a downloaded file.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The text.</returns>
    private static async Task<string> TextAsync(Result<DownloadableFile> file)
    {
        using var reader = new StreamReader(file.Ok().Content, Encoding.UTF8);
        return await reader.ReadToEndAsync(Token);
    }

    /// <summary>
    /// A CAdES file with the digest by which another tool names its signature.
    /// </summary>
    /// <param name="signer">Who signs.</param>
    /// <param name="content">What is signed, or <see langword="null"/> for any text.</param>
    /// <param name="detached">Whether the content stays outside.</param>
    /// <returns>The file and the digest.</returns>
    private static (byte[] Signed, string Digest) Signature(X509Certificate2 signer, byte[]? content = null, bool detached = false)
    {
        var signed = SignedElsewhere.Cades(content ?? "Contract"u8.ToArray(), detached, signer);
        var cms = new SignedCms();
        cms.Decode(signed);
        return (signed, Convert.ToHexStringLower(SHA256.HashData(cms.SignerInfos[0].GetSignature())));
    }

    /// <summary>
    /// Turns the service on with a conclusion about one signature.
    /// </summary>
    /// <param name="mark">What tells its reports from others.</param>
    /// <param name="digest">The signature.</param>
    private void Answers(string mark, string digest)
    {
        World.European.IsConfigured = true;
        World.European.Answer = ScriptedEuropeanValidator.Done(
            mark,
            new EuropeanFinding(digest, "TOTAL_PASSED", null, "QESig", DocumentWorld.Start.AddDays(-1), EuropeanTimeSource.Claimed, "CAdES-BASELINE-B"));
    }

    /// <summary>
    /// Sends an import into organization A.
    /// </summary>
    /// <param name="commit">Whether the documents are created.</param>
    /// <param name="files">The files.</param>
    /// <returns>The report.</returns>
    private async Task<Result<ImportReportDto>> SendAsync(bool commit, params (string Name, byte[] Content)[] files)
    {
        var uploads = Array.ConvertAll(files, static f => new FileUpload(new MemoryStream(f.Content), f.Name, "application/octet-stream", f.Content.Length));
        return await World.As(World.RegistrarA).SendAsync(new ImportDocumentsCommand(commit, World.World.A.Id, null, [], uploads));
    }

    /// <summary>
    /// Imports files.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <returns>The first document.</returns>
    private async Task<Guid> ImportedAsync(params (string Name, byte[] Content)[] files)
    {
        var report = (await SendAsync(commit: true, files)).Ok();
        Assert.All(report.Files, static f => Assert.Null(f.ErrorCode));
        return report.Files[0].DocumentId!.Value;
    }

    /// <summary>
    /// Imports one signature file that holds its document.
    /// </summary>
    /// <param name="signed">The file.</param>
    /// <returns>The document.</returns>
    private Task<Guid> ImportedAsync(byte[] signed) => ImportedAsync(("contract.p7s", signed));

    /// <summary>
    /// Reads an import as the card does.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The import.</returns>
    private async Task<DocumentImportDto> ReadAsync(Guid id) => (await World.As(World.RegistrarA).SendAsync(new GetDocumentImportQuery(id))).Ok();

    /// <summary>
    /// The storage keys of the kept reports.
    /// </summary>
    /// <returns>The keys.</returns>
    private async Task<List<string>> KeysAsync()
    {
        await using var db = World.OpenContext();
        return await db.EuropeanReports.AsNoTracking().Select(static r => r.File.StorageKey).OrderBy(static k => k).ToListAsync(Token);
    }
}
