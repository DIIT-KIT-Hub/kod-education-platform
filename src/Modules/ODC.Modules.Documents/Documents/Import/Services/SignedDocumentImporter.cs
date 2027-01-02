using System.Globalization;
using System.Net.Mime;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Domain;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Services;

/// <summary>
/// Makes documents of files signed elsewhere: it inspects a file with its signatures and registers what it holds, one
/// transaction a file. The received file is always kept byte for byte.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="inspector">Judges the signatures.</param>
/// <param name="lane">The server's lane of the import.</param>
/// <param name="files">The space and the clean-up of the files.</param>
/// <param name="storage">The private storage.</param>
/// <param name="scan">Looks for malware.</param>
/// <param name="numbers">Gives the registration numbers.</param>
/// <param name="european">Has signatures checked by the trusted lists of the EU.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class SignedDocumentImporter(
    OrganizationDbContext db,
    ISignatureInspector inspector,
    DocumentImportLane lane,
    DocumentFiles files,
    IFileStorage storage,
    UploadScan scan,
    IDocumentNumberGenerator numbers,
    EuropeanChecks european,
    IAuditLogger audit,
    TimeProvider timeProvider)
{
    /// <summary>
    /// How often a number taken meanwhile is replaced by the next one.
    /// </summary>
    private const int RegistrationAttempts = 3;

    /// <summary>
    /// What the malware scanner's records call the files.
    /// </summary>
    private const string ScanKind = "imported document";

    /// <summary>
    /// Tells the verdicts of an import for the audit trail: numbers only, neither a name nor a file.
    /// </summary>
    /// <param name="signatures">The signatures.</param>
    /// <returns>The counts.</returns>
    public static string Count(IEnumerable<ImportVerdict> signatures)
    {
        var counts = signatures.GroupBy(static v => v).OrderBy(static g => g.Key).Select(static g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}: {g.Count()}"));
        return string.Join(", ", counts);
    }

    /// <summary>
    /// Inspects a signed file: nothing is stored.
    /// </summary>
    /// <param name="signed">The file.</param>
    /// <param name="original">The file a separate signature signs, if one was sent.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds, or why it cannot be imported.</returns>
    public async Task<Result<ImportDraft>> InspectAsync(FileUpload signed, FileUpload? original, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(signed);
        if (signed.Length > DocumentFileRules.MaxSignatureSize)
        {
            return ImportRefusals.TooLarge(DocumentFileRules.MaxSignatureSize / 1024 / 1024);
        }

        if (original is { Length: > DocumentFileRules.MaxDocumentSize })
        {
            return ImportRefusals.TooLarge(DocumentFileRules.MaxDocumentSize / 1024 / 1024);
        }

        foreach (var upload in new[] { signed, original }.OfType<FileUpload>())
        {
            if (await scan.RefuseAsync(upload, ScanKind, AuditTrail.Organization, cancellationToken) is { } infected)
            {
                return infected;
            }
        }

        var content = await ReadAsync(signed.Content, signed.Length, cancellationToken);
        var digest = Convert.ToHexStringLower(SHA256.HashData(content));
        if (await db.DocumentImports.AnyAsync(i => i.ContainerSha256 == digest, cancellationToken))
        {
            return ImportRefusals.Duplicate();
        }

        var beside = original is null ? null : new InspectedFile(Path.GetFileName(original.FileName), await ReadAsync(original.Content, original.Length, cancellationToken));
        var source = new SignedContainer(Path.GetFileName(signed.FileName), content, beside, timeProvider.GetUtcNow());
        var inspected = await InspectAsync(source, cancellationToken);
        if (!inspected.IsSuccess)
        {
            return inspected.Error;
        }

        var found = inspected.Value;
        if (!found.Signatures.Any(static s => s.IsConfirmed))
        {
            return ImportRefusals.Unconfirmed(found.Signatures.Any(static s => s.Verdict == ImportVerdict.Invalid));
        }

        if (found.Files.Count > Document.MaxAnnexes + 1)
        {
            return Error.Validation(Texts.T("У контейнері понад {0} файлів. Такий контейнер імпортувати не можна.", Document.MaxAnnexes + 1), ImportRefusals.TooManyFilesCode);
        }

        var contents = new List<ImportContent>();
        foreach (var file in found.Files)
        {
            var described = Describe(file, ReferenceEquals(file.Content, content));
            if (!described.IsSuccess)
            {
                return described.Error;
            }

            // What a signature file holds inside is looked at as well: the scanner does not open every container.
            var isNew = !described.Value.IsContainer && !ReferenceEquals(file, beside);
            if (isNew && await ScanAsync(described.Value, cancellationToken) is { } infected)
            {
                return infected;
            }

            contents.Add(described.Value);
        }

        return new ImportDraft(signed, digest, found, contents, source);
    }

    /// <summary>
    /// Judges the signatures of a file in the server's lane.
    /// </summary>
    /// <param name="container">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What it holds, or why it cannot be read.</returns>
    public async Task<Result<InspectedContainer>> InspectAsync(SignedContainer container, CancellationToken cancellationToken)
    {
        using var turn = await lane.EnterAsync(cancellationToken);
        if (turn is null)
        {
            return ImportRefusals.Busy();
        }

        var inspected = await inspector.InspectAsync(container, cancellationToken);
        return inspected.IsSuccess ? inspected : ImportRefusals.Explain(inspected.Error);
    }

    /// <summary>
    /// Registers the document of an inspected file with its annexes. Signatures whose issuer the Ukrainian list does not name are
    /// checked by the trusted lists of the EU first, outside every lane and transaction; whatever becomes of that check, the
    /// document is registered.
    /// </summary>
    /// <param name="draft">The file.</param>
    /// <param name="details">What the document is registered with.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or why it was not created.</returns>
    public async Task<Result<Document>> SaveAsync(ImportDraft draft, ImportDetails details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(details);

        var check = await european.CheckAsync(draft.Source, draft.Container.Signatures, cancellationToken);

        // The space of every file is held until the document is saved (audit RATE-01).
        var reserved = await files.ReserveAsync(details.AuthorId, draft.Upload with { Length = draft.Size + check.Size }, cancellationToken);
        if (!reserved.IsSuccess)
        {
            return reserved.Error;
        }

        await using var space = reserved.Value;
        var keys = new List<string>();
        var isSaved = false;
        try
        {
            var result = await DomainErrors.RunGuardedAsync<Document>(async () =>
            {
                draft.Upload.Content.Position = 0;
                var blob = await storage.SaveAsync(draft.Upload.Content, DocumentFiles.Category, DocumentFileRules.MaxSignatureSize, cancellationToken);
                keys.Add(blob.StorageKey);
                var container = new StoredFile(draft.Upload.FileName, TypeOf(draft.Container.Format), blob.Size, blob.Sha256, blob.StorageKey);
                var stored = new List<StoredFile>();
                foreach (var content in draft.Contents)
                {
                    if (content.IsContainer)
                    {
                        stored.Add(new StoredFile(content.File.Name, content.ContentType, blob.Size, blob.Sha256, blob.StorageKey));
                        continue;
                    }

                    using var stream = new MemoryStream(content.File.Content, writable: false);
                    var inner = await storage.SaveAsync(stream, DocumentFiles.Category, DocumentFileRules.MaxDocumentSize, cancellationToken);
                    keys.Add(inner.StorageKey);
                    stored.Add(new StoredFile(content.File.Name, content.ContentType, inner.Size, inner.Sha256, inner.StorageKey));
                }

                var reports = await european.StoreAsync(check, keys, cancellationToken);
                return await RegisterAsync(draft, details, new StoredImport(container, stored, check, reports), cancellationToken);
            });

            isSaved = result.IsSuccess;
            return result;
        }
        finally
        {
            if (!isSaved)
            {
                Forget();
                foreach (var key in keys)
                {
                    await files.DeleteUnsavedAsync(key);
                }
            }
        }
    }

    /// <summary>
    /// Reads a file whole; its size was checked.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="length">Its length.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private static async Task<byte[]> ReadAsync(Stream content, long length, CancellationToken cancellationToken)
    {
        var bytes = new byte[length];
        content.Position = 0;
        await content.ReadExactlyAsync(bytes, cancellationToken);
        content.Position = 0;
        return bytes;
    }

    /// <summary>
    /// The type a document of the file is served as: one the cabinet knows when its bytes agree with its name, else a file
    /// that is only downloaded.
    /// </summary>
    /// <param name="file">The document.</param>
    /// <param name="isContainer">Whether it is the received file itself.</param>
    /// <returns>The document, or why it is refused.</returns>
    private static Result<ImportContent> Describe(InspectedFile file, bool isContainer)
    {
        if (!isContainer && file.Content.Length > DocumentFileRules.MaxDocumentSize)
        {
            return ImportRefusals.TooLarge(DocumentFileRules.MaxDocumentSize / 1024 / 1024);
        }

        var name = Path.GetFileName(file.Name);
        var type = DocumentFileRules.ResolveDocumentType(name);
        if (type is null && file.Content.AsSpan().StartsWith("%PDF-"u8))
        {
            // A signature file rarely keeps the extension of what it holds (contract.p7s): the most usual one is told.
            name = $"{name}.pdf";
            type = MediaTypeNames.Application.Pdf;
        }

        if (type is null)
        {
            return new ImportContent(file with { Name = name }, MediaTypeNames.Application.Octet, isContainer);
        }

        var header = file.Content.AsSpan(0, Math.Min(file.Content.Length, FileSignatures.HeaderLength));
        return FileSignatures.Matches(name, header) ? new ImportContent(file with { Name = name }, type, isContainer) : FileSignatures.Mismatch(name);
    }

    /// <summary>
    /// The type the received file is served as.
    /// </summary>
    /// <param name="format">The format of its signatures.</param>
    /// <returns>The type.</returns>
    private static string TypeOf(SignatureFormat format) => DocumentService.GetSignatureContentType(format);

    /// <summary>
    /// A title from the name of a file.
    /// </summary>
    /// <param name="fileName">The name.</param>
    /// <returns>The title.</returns>
    private static string TitleOf(string fileName)
    {
        var title = Path.GetFileNameWithoutExtension(fileName);
        title = string.IsNullOrWhiteSpace(title) ? fileName : title;
        return title.Length <= Document.TitleMaxLength ? title : title[..Document.TitleMaxLength];
    }

    /// <summary>
    /// Looks for malware in a document taken out of a signature file.
    /// </summary>
    /// <param name="content">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private async Task<Error?> ScanAsync(ImportContent content, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream(content.File.Content, writable: false);
        return await scan.RefuseAsync(new FileUpload(stream, content.File.Name, content.ContentType, stream.Length), ScanKind, AuditTrail.Organization, cancellationToken);
    }

    /// <summary>
    /// Saves the document with its annexes, the import and the audit entry in one transaction.
    /// </summary>
    /// <param name="draft">The file.</param>
    /// <param name="details">What the document is registered with.</param>
    /// <param name="stored">What was stored for it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The document, or the refusal of a file somebody imported meanwhile.</returns>
    private async Task<Result<Document>> RegisterAsync(ImportDraft draft, ImportDetails details, StoredImport stored, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await ModelRules.InTransactionAsync(
                    db,
                    async ct =>
                    {
                        // The strategy may run the body again after a broken connection: nothing of the time before counts.
                        Forget();
                        var documents = await BuildAsync(details, stored.Documents, ct);
                        var main = documents[0];
                        var now = timeProvider.GetUtcNow();
                        var import = new DocumentImport(main.Id, draft.Container.Format, stored.Container, details.AuthorId, now, details.DocumentDate);
                        import.Record(draft.Container.Signatures, now);
                        _ = stored.Check.ApplyTo(import, stored.Reports, now);
                        db.Documents.AddRange(documents);
                        db.DocumentImports.Add(import);
                        audit.Add(AuditActions.DocumentImported, nameof(Document), main.Id.ToString(), $"{main.RegistrationNumber}: {draft.Container.Format}; {Count(import.Signatures.Select(static s => s.Verdict))}{EuropeanChecks.Describe(import)}");
                        await db.SaveChangesAsync(ct);
                        return main;
                    },
                    (main, ct) => db.Documents.AnyAsync(d => d.Id == main.Id, ct),
                    cancellationToken);
            }
            catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, DocumentImportConfiguration.ContainerIndex))
            {
                return ImportRefusals.Duplicate();
            }
            catch (DbUpdateException exception) when (attempt < RegistrationAttempts && DatabaseErrors.IsUniqueViolation(exception, DocumentConfiguration.NumberIndex))
            {
                Forget();
            }
        }
    }

    /// <summary>
    /// Makes the document and its annexes.
    /// </summary>
    /// <param name="details">What the document is registered with.</param>
    /// <param name="stored">The files: the first is the document's, the others its annexes'.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The documents, the main one first.</returns>
    private async Task<List<Document>> BuildAsync(ImportDetails details, List<StoredFile> stored, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var number = await numbers.GetNextAsync(details.Type, details.UnitCode, cancellationToken);
        var title = string.IsNullOrWhiteSpace(details.Title) ? TitleOf(stored[0].FileName) : details.Title;
        var main = new Document(number, title, null, details.Type.Id, details.AuthorId, details.UnitId, stored[0]);

        main.FillIn(details.Fields, details.Tags);
        main.SetCounterparties(details.Counterparties);
        List<Document> documents = [main];
        for (var order = 1; order < stored.Count; order++)
        {
            var annexNumber = $"{number}/{order.ToString(CultureInfo.InvariantCulture)}";
            if (annexNumber.Length > Document.RegistrationNumberMaxLength)
            {
                annexNumber = await numbers.GetNextAsync(details.Type, details.UnitCode, cancellationToken);
            }

            var annex = new Document(annexNumber, TitleOf(stored[order].FileName), null, details.Type.Id, details.AuthorId, details.UnitId, stored[order]);
            annex.Join(main, order, now);
            documents.Add(annex);
        }

        main.CountAnnexes(documents.Count - 1);
        documents.ForEach(static d => d.AcceptAsImported());
        return documents;
    }

    /// <summary>
    /// Forgets the documents and the audit entries of an attempt that was not saved.
    /// </summary>
    private void Forget()
    {
        db.DiscardChanges();
        audit.Discard();
    }
}
