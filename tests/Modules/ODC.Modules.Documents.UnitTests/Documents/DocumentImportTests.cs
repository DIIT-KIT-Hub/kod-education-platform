using System.Security.Cryptography.X509Certificates;
using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Import.Commands.ImportDocuments;
using ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Dtos;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Import.Queries.DownloadImportContainer;
using ODC.Modules.Documents.Documents.Import.Queries.GetDocumentImport;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The import of documents signed outside the cabinet, over the real inspection with a test authority: what is stored and
/// what is refused, who may import and check again, and that such a document never takes part in the work of the cabinet's own.
/// </summary>
public sealed class DocumentImportTests : DocumentTestBase, IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// The code of a counterparty (the right check digit).
    /// </summary>
    private const string Edrpou = "14360570";

    /// <summary>
    /// The trusted test authority.
    /// </summary>
    private readonly TestAuthority _authority = new();

    /// <summary>
    /// The structure checks of signed PDFs.
    /// </summary>
    private readonly PdfInspection _pdf = new(PdfLimits.Default);

    /// <summary>
    /// The XML checks within their limits.
    /// </summary>
    private readonly XadesInspection _xml = new(XadesLimits.Default);

    /// <summary>
    /// A signer whose certificate is in force at the world's moment.
    /// </summary>
    private readonly X509Certificate2 _signer;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentImportTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public DocumentImportTests(PostgresDatabase database)
        : base(database)
    {
        _signer = _authority.Issue(TestAuthority.Person("Шевченко", "Тарас Григорович"), DocumentWorld.Start.AddYears(-1), DocumentWorld.Start.AddDays(30));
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
        _signer.Dispose();
        _authority.Dispose();
        _pdf.Dispose();
        _xml.Dispose();
        Dispose();
        GC.SuppressFinalize(this);
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task A_trial_tells_what_would_happen_and_stores_nothing()
    {
        var report = (await ImportAsync(World.RegistrarA, commit: false, ("contract.pdf", SignedPdf()))).Ok();

        Assert.Equal((false, 1, 0), (report.IsCommitted, report.Accepted, report.Refused));
        var line = Assert.Single(report.Files);
        Assert.Null(line.DocumentId);
        Assert.Equal(ImportVerdict.ValidNoTimeProof, Assert.Single(line.Signatures).Verdict);
        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.Documents.AnyAsync(Token));
        Assert.Empty(World.Audit.Entries);
    }

    [Fact]
    public async Task An_imported_document_is_kept_byte_for_byte_without_a_route()
    {
        var content = SignedPdf();

        var id = await ImportedAsync("contract.pdf", content);

        var card = await GetAsync(World.RegistrarA, id);
        Assert.Equal((DocumentOrigin.Imported, DocumentStatus.Signed, "contract"), (card.Origin, card.Status, card.Title));
        Assert.Empty(card.Stages);
        Assert.Empty(card.Signatures);
        var import = (await World.As(World.RegistrarA).SendAsync(new GetDocumentImportQuery(id))).Ok();
        Assert.Equal((World.RegistrarA.Id, SignatureFormat.PAdES, true), (import.ImportedBy.Id, import.Format, import.CanRecheck));
        using var file = (await World.As(World.RegistrarA).SendAsync(new DownloadImportContainerQuery(id))).Ok().Content;
        using var bytes = new MemoryStream();
        await file.CopyToAsync(bytes, Token);
        Assert.Equal(content, bytes.ToArray());
        Assert.Contains(AuditActions.DocumentImported, World.Audit.Actions());
    }

    [Fact]
    public async Task A_separate_signature_is_imported_with_its_original()
    {
        var original = Encoding.UTF8.GetBytes("Договір № 7");
        var signature = SignedElsewhere.Cades(original, detached: true, _signer);

        var report = (await ImportAsync(World.RegistrarA, commit: true, ("contract.txt", original), ("contract.txt.p7s", signature))).Ok();

        var line = Assert.Single(report.Files);
        Assert.Equal((1, 0), (line.File, line.Original));
        var document = await World.Db.Documents.AsNoTracking().SingleAsync(Token);
        Assert.Equal("contract.txt", document.File.FileName);
        Assert.Equal(original, World.Files.Stored[document.File.StorageKey]);
        var import = await World.Db.DocumentImports.AsNoTracking().SingleAsync(Token);
        Assert.Equal(signature, World.Files.Stored[import.Container.StorageKey]);
    }

    [Fact]
    public async Task What_cannot_be_confirmed_is_refused_and_the_rest_is_imported()
    {
        var wrong = SignedElsewhere.Cades(Encoding.UTF8.GetBytes("Інше"), detached: true, _signer);

        var report = (await ImportAsync(
            World.RegistrarA,
            commit: true,
            ("good.pdf", SignedPdf()),
            ("bad.txt", Encoding.UTF8.GetBytes("Договір")),
            ("bad.txt.p7s", wrong),
            ("alone.p7s", wrong),
            ("plain.pdf", SignedElsewhere.PlainPdf("Plain")))).Ok();

        Assert.Equal((1, 3), (report.Accepted, report.Refused));
        Assert.Equal([null, "signature_invalid", DocumentSignatureVerifier.OriginalMissingCode, DocumentSignatureVerifier.NoSignaturesCode], report.Files.Select(static f => f.ErrorCode));
        Assert.Equal(1, await World.Db.Documents.CountAsync(Token));
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.DocumentImportRefused);
        Assert.DoesNotContain("bad.txt", entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_same_file_is_imported_once()
    {
        var content = SignedPdf();
        await ImportedAsync("contract.pdf", content);

        var again = (await ImportAsync(World.RegistrarA, commit: true, ("copy.pdf", content))).Ok();

        Assert.Equal(ImportRefusals.DuplicateCode, Assert.Single(again.Files).ErrorCode);
        Assert.Equal(1, await World.Db.Documents.CountAsync(Token));
    }

    [Fact]
    public async Task A_signature_with_bytes_added_behind_it_is_no_second_document()
    {
        // Security test S9-01: the duplicate is known by the digest of the whole file, and the decoder ignored what
        // follows the signature, so the same signed contract entered the register once more with every byte added.
        var original = Encoding.UTF8.GetBytes("Договір № 7");
        var signature = SignedElsewhere.Cades(original, detached: true, _signer);
        (await ImportAsync(World.RegistrarA, commit: true, ("contract.txt", original), ("contract.txt.p7s", signature))).Ok();

        var again = (await ImportAsync(World.RegistrarA, commit: true, ("contract.txt", original), ("contract.txt.p7s", [.. signature, .. "додано"u8]))).Ok();

        Assert.Equal((0, 1), (again.Accepted, again.Refused));
        Assert.Equal(1, await World.Db.Documents.CountAsync(Token));
    }

    [Fact]
    public async Task A_file_twice_in_one_request_is_imported_once()
    {
        var content = SignedPdf();

        var report = (await ImportAsync(World.RegistrarA, commit: true, ("a.pdf", content), ("b.pdf", content))).Ok();

        Assert.Equal([null, ImportRefusals.DuplicateCode], report.Files.Select(static f => f.ErrorCode));
    }

    [Fact]
    public async Task An_imported_document_keeps_the_fields_of_its_type_and_its_counterparties()
    {
        var type = await TypeAsync();
        var counterparty = new Counterparty(CounterpartyKind.LegalEntity, "ТОВ «Приклад»", Edrpou);
        await using (var db = World.OpenContext())
        {
            db.Add(counterparty);
            await db.SaveChangesAsync(Token);
        }

        var item = new ImportItemInputDto
        {
            File = 0,
            TypeId = type,
            Fields = [new() { Key = "sum", Value = "1500.5" }, new() { Key = "note", Value = " Архів " }],
            CounterpartyIds = [counterparty.Id],
        };
        var line = Assert.Single((await ImportAsync(item, commit: true)).Ok().Files);

        Assert.Null(line.ErrorCode);
        await using var read = World.OpenContext();
        var document = await read.Documents.AsNoTracking().SingleAsync(d => d.Id == line.DocumentId, Token);
        Assert.Equal([("sum", "Сума", "1500.5"), ("note", "Примітка", "Архів")], document.Fields.Select(static f => (f.Key, f.Label, f.Value)));
        Assert.Equal(counterparty.Id, Assert.Single(await read.Set<DocumentCounterparty>().AsNoTracking().Where(c => c.DocumentId == document.Id).ToListAsync(Token)).CounterpartyId);
    }

    [Fact]
    public async Task What_a_type_does_not_allow_is_refused_before_anything_is_stored()
    {
        var type = await TypeAsync();
        ImportItemInputDto Item(params DocumentFieldInputDto[] fields) => new() { File = 0, TypeId = type, Fields = [.. fields] };

        // A trial reads the files before the form is filled in, but never takes a wrong value.
        Assert.Equal(1, (await ImportAsync(Item(), commit: false)).Ok().Accepted);
        Assert.Equal(ErrorType.Validation, (await ImportAsync(Item(new DocumentFieldInputDto { Key = "sum", Value = "багато" }), commit: false)).Failure());

        Assert.Equal(ErrorType.Validation, (await ImportAsync(Item(), commit: true)).Failure());
        Assert.Equal(ErrorType.Validation, (await ImportAsync(Item(new() { Key = "sum", Value = "1" }, new() { Key = "other", Value = "1" }), commit: true)).Failure());
        Assert.Equal(ErrorType.Validation, (await ImportAsync(new ImportItemInputDto { File = 0, CounterpartyIds = [Guid.NewGuid()] }, commit: true)).Failure());
        Assert.False(await World.Db.Documents.AnyAsync(Token));
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task One_file_belongs_to_one_document_only()
    {
        List<ImportItemInputDto> items = [new() { File = 0 }, new() { File = 0 }];
        var command = new ImportDocumentsCommand(true, World.World.A.Id, null, items, [Upload("a.pdf")]);

        var refused = await World.As(World.RegistrarA).SendAsync(command);

        Assert.Equal((ErrorType.Validation, "import_pairing"), (refused.Failure(), refused.Error?.Code));
    }

    [Fact]
    public async Task The_limits_hold_the_number_of_files_and_the_day()
    {
        World.Import.FilesPerDay = 1;
        var tooMany = Enumerable.Range(0, ImportDocumentsCommand.MaxFiles + 1).Select(static i => ($"{i}.pdf", new byte[] { 1 })).ToArray();
        Assert.Equal(ErrorType.Validation, (await ImportAsync(World.RegistrarA, commit: false, tooMany)).Failure());

        // A trial takes nothing from the day.
        (await ImportAsync(World.RegistrarA, commit: false, ("a.pdf", SignedPdf("A")))).Ok();
        await ImportedAsync("a.pdf", SignedPdf("A"));
        var refused = await ImportAsync(World.RegistrarA, commit: true, ("b.pdf", SignedPdf("B")));

        Assert.Equal("too_many_requests", refused.Error?.Code);
        Assert.Equal(1, await World.Db.Documents.CountAsync(Token));
    }

    [Fact]
    public async Task A_server_that_cannot_check_now_imports_nothing()
    {
        World.Inspector.Refusal = new Error("signature_unverifiable", "Недоступно", ErrorType.Unavailable);

        var refused = await ImportAsync(World.RegistrarA, commit: true, ("a.pdf", SignedPdf()));

        Assert.Equal((ErrorType.Unavailable, "signature_unverifiable"), (refused.Failure(), refused.Error?.Code));
        Assert.Empty(World.Files.Stored);
    }

    [Fact]
    public async Task Importing_needs_the_permission_and_a_unit_of_ones_own()
    {
        Assert.Equal(ErrorType.Forbidden, (await ImportAsync(World.AuthorA, commit: false, ("a.pdf", SignedPdf()))).Failure());

        var foreign = await World.As(World.RegistrarA).SendAsync(new ImportDocumentsCommand(false, World.World.BProj.Id, null, [], [Upload("a.pdf")]));
        Assert.Equal(ErrorType.Validation, foreign.Failure());
        Assert.Empty(World.Inspector.Inspected);
    }

    [Fact]
    public async Task An_imported_document_is_archived_but_neither_deleted_nor_shown_to_others()
    {
        var id = await ImportedAsync("contract.pdf", SignedPdf());

        Assert.False((await World.As(World.RegistrarA).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await World.As(World.ReaderA).SendAsync(new GetDocumentImportQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.ReaderA).SendAsync(new DownloadImportContainerQuery(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await World.As(World.ReaderA).SendAsync(new RecheckImportCommand(id))).Failure());
        var actions = (await GetAsync(World.RegistrarA, id)).Actions;
        Assert.Equal((false, false, false, false, true), (actions.CanEdit, actions.CanSubmit, actions.CanSign, actions.CanDelete, actions.CanArchive));
    }

    [Fact]
    public async Task The_register_filters_by_the_origin()
    {
        var own = await CreateAsync();
        var imported = await ImportedAsync("contract.pdf", SignedPdf());
        var session = World.As(World.RegistrarA);

        var brought = (await session.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Accessible, Origin = DocumentOrigin.Imported })).Ok();
        var made = (await session.SendAsync(new ListDocumentsQuery { Scope = DocumentScope.Accessible, Origin = DocumentOrigin.Created })).Ok();

        Assert.Equal((imported, DocumentOrigin.Imported), (Assert.Single(brought.Items).Id, brought.Items[0].Origin));
        Assert.Equal(own, Assert.Single(made.Items).Id);
    }

    [Fact]
    public async Task A_check_anew_records_what_time_changed_and_a_failed_one_changes_nothing()
    {
        var id = await ImportedAsync("contract.pdf", SignedPdf());
        World.Clock.Now = DocumentWorld.Start.AddDays(60);

        World.Inspector.Refusal = new Error("signature_unverifiable", "Недоступно", ErrorType.Unavailable);
        Assert.Equal(ErrorType.Unavailable, (await World.As(World.RegistrarA).SendAsync(new RecheckImportCommand(id))).Failure());
        Assert.Equal(ImportVerdict.ValidNoTimeProof, await VerdictAsync(id));

        World.Inspector.Refusal = null;
        Assert.True((await World.As(World.RegistrarA).SendAsync(new RecheckImportCommand(id))).IsSuccess);
        Assert.Equal(ImportVerdict.Indeterminate, await VerdictAsync(id));
        Assert.Contains(AuditActions.DocumentImportRechecked, World.Audit.Actions());
    }

    [Fact]
    public async Task The_protocol_and_the_public_page_say_that_it_was_imported()
    {
        var id = await ImportedAsync("contract.pdf", SignedPdf());
        var session = World.As(World.RegistrarA);

        var protocol = (await session.SendAsync(new GetDocumentVerificationQuery(id))).Ok();
        Assert.Empty(protocol.Signatures);
        Assert.Single(protocol.ImportedSignatures!);

        var code = (await session.SendAsync(new CreateVerificationCodeCommand(id))).Ok();
        var address = VerificationAddress.Read(code.Address![(code.Address!.LastIndexOf('/') + 1)..]);
        var facts = await session.Get<PublicVerification>().FindAsync(VerificationCodes.HashOf(address!.Code), Token);
        Assert.NotNull(facts);
        Assert.True(facts.IsImported);
        Assert.Empty(facts.Signatures);
        Assert.Equal(ImportVerdict.ValidNoTimeProof, Assert.Single(facts.ImportedSignatures).Verdict);
    }

    /// <summary>
    /// A PDF signed by the test's signer.
    /// </summary>
    /// <param name="title">What tells it from another one.</param>
    /// <returns>The file.</returns>
    private byte[] SignedPdf(string title = "Order") => SignedElsewhere.Pdf(SignedElsewhere.PlainPdf(title), _signer);

    /// <summary>
    /// Sends an import into organization A, the files paired by their names.
    /// </summary>
    /// <param name="user">Who imports.</param>
    /// <param name="commit">Whether the documents are created.</param>
    /// <param name="files">The files.</param>
    /// <returns>The report.</returns>
    private async Task<Result<ImportReportDto>> ImportAsync(User user, bool commit, params (string Name, byte[] Content)[] files)
    {
        var uploads = Array.ConvertAll(files, static f => new FileUpload(new MemoryStream(f.Content), f.Name, "application/octet-stream", f.Content.Length));
        return await World.As(user).SendAsync(new ImportDocumentsCommand(commit, World.World.A.Id, null, [], uploads));
    }

    /// <summary>
    /// Sends one signed PDF with what the form says of it.
    /// </summary>
    /// <param name="item">What the document is registered with.</param>
    /// <param name="commit">Whether it is created.</param>
    /// <returns>The report.</returns>
    private async Task<Result<ImportReportDto>> ImportAsync(ImportItemInputDto item, bool commit)
    {
        var content = SignedPdf();
        var upload = new FileUpload(new MemoryStream(content), "contract.pdf", "application/pdf", content.Length);
        return await World.As(World.RegistrarA).SendAsync(new ImportDocumentsCommand(commit, World.World.A.Id, null, [item], [upload]));
    }

    /// <summary>
    /// Adds a type with a required sum and a note.
    /// </summary>
    /// <returns>The type.</returns>
    private async Task<Guid> TypeAsync()
    {
        var type = new DocumentType("bill", "Рахунок");
        type.Define(
        [
            new DocumentFieldDefinition("sum", "Сума", DocumentFieldKind.Number, true, null, []),
            new DocumentFieldDefinition("note", "Примітка", DocumentFieldKind.Text, false, 50, []),
        ]);
        await using var db = World.OpenContext();
        db.Add(type);
        await db.SaveChangesAsync(Token);
        return type.Id;
    }

    /// <summary>
    /// Imports one file.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="content">The content.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> ImportedAsync(string name, byte[] content)
    {
        var line = Assert.Single((await ImportAsync(World.RegistrarA, commit: true, (name, content))).Ok().Files);
        Assert.Null(line.ErrorCode);
        return line.DocumentId!.Value;
    }

    /// <summary>
    /// The verdict on the only signature of an imported document.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The verdict.</returns>
    private async Task<ImportVerdict> VerdictAsync(Guid id)
        => Assert.Single((await World.As(World.RegistrarA).SendAsync(new GetDocumentImportQuery(id))).Ok().Signatures).Verdict;
}
