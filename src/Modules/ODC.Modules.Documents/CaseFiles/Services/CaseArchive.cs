using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Dtos;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Services;

/// <summary>
/// Writes the archive package of a case (scoped): a ZIP with every document, its signatures as the cabinet keeps them, their long-term copies and the
/// protocol of their verification, the evidence record of a stamped case, the inventory and a manifest with the digest of every entry. It is written
/// a file at a time, so a case of any size takes the memory of one buffer. A file that is not the registered one ends the
/// work before the package is whole.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="visibility">Which documents the user sees.</param>
/// <param name="storage">The private files.</param>
/// <param name="verification">Reads the protocol of a document.</param>
/// <param name="reports">Writes the inventory as a table.</param>
/// <param name="time">The clock.</param>
internal sealed class CaseArchive(
    OrganizationDbContext db,
    CaseFileDesk desk,
    DocumentVisibility visibility,
    IFileStorage storage,
    IRequestHandler<GetDocumentVerificationQuery, Result<DocumentVerificationDto>> verification,
    IReportWriter reports,
    TimeProvider time)
{
    /// <summary>
    /// The version of the layout, named in the manifest.
    /// </summary>
    public const int FormatVersion = 1;

    /// <summary>
    /// The error code of a case with documents the user does not see.
    /// </summary>
    public const string HiddenCode = "casefile_documents_hidden";

    /// <summary>
    /// How many bytes are copied at once.
    /// </summary>
    private const int BufferSize = 81920;

    /// <summary>
    /// The longest name of a file inside the package.
    /// </summary>
    private const int NameMaxLength = 100;

    /// <summary>
    /// How the JSON files are written: readable, Ukrainian letters as they are (the files are never shown as HTML).
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// The characters no name inside the package has.
    /// </summary>
    private static readonly SearchValues<char> Forbidden = SearchValues.Create("<>:\"/\\|?*");

    /// <summary>
    /// The name of the package of a case.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <returns>The name of the file.</returns>
    public static string NameOf(CaseFile caseFile)
    {
        ArgumentNullException.ThrowIfNull(caseFile);
        return string.Create(CultureInfo.InvariantCulture, $"case-{caseFile.Year}-{SafeName(caseFile.Index, "case")}.zip");
    }

    /// <summary>
    /// Finds a case whose package the user may have: it is closed, and they see every document of it.
    /// </summary>
    /// <param name="caseFileId">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The case, or the refusal.</returns>
    public async Task<Result<CaseFile>> FindAllowedAsync(Guid caseFileId, CancellationToken cancellationToken)
    {
        var found = await desk.FindKeptAsync(caseFileId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found;
        }

        if (found.Value.State is not (CaseFileState.Closed or CaseFileState.Transferred))
        {
            return Error.Validation(Texts.T("Архівний пакет можна завантажити лише для закритої або переданої справи."));
        }

        var documents = db.Documents.AsNoTracking().Where(d => d.CaseFileId == caseFileId);
        var visible = await visibility.FilterVisibleAsync(documents, cancellationToken);
        return await visible.CountAsync(cancellationToken) == await documents.CountAsync(cancellationToken)
            ? found
            : new Error(HiddenCode, Texts.T("У справі є документи, до яких Ви не маєте доступу. Архівний пакет може завантажити лише той, хто бачить їх усі."), ErrorType.Forbidden);
    }

    /// <summary>
    /// Writes the package.
    /// </summary>
    /// <param name="caseFileId">The case, whose documents the user sees all.</param>
    /// <param name="output">Where to write.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Nothing once the package is whole, or why there is none: a server busy with other files.</returns>
    public async Task<Error?> WriteAsync(Guid caseFileId, Stream output, CancellationToken cancellationToken)
    {
        var caseFile = await db.CaseFiles.AsNoTracking().Include(static c => c.OrganizationUnit).SingleAsync(c => c.Id == caseFileId, cancellationToken);
        var ids = await InOrder(db.Documents.AsNoTracking().Where(d => d.CaseFileId == caseFileId)).Select(static d => d.Id).ToListAsync(cancellationToken);
        List<ArchiveEntryDto> entries = [];
        List<ArchiveDocumentDto> documents = [];

        // Not disposed when something fails: the end of the package (its central directory) is written only for a whole one.
        var zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, leaveOpen: true, entryNameEncoding: null, cancellationToken);
        for (var position = 1; position <= ids.Count; position++)
        {
            documents.Add(await WriteDocumentAsync(zip, entries, ids[position - 1], position, cancellationToken));
        }

        var described = new ArchiveCaseDto(
            caseFile.Year,
            caseFile.Index,
            caseFile.Title,
            caseFile.OrganizationUnit!.Name,
            caseFile.RetentionKind,
            caseFile.RetentionYears,
            caseFile.ScheduleReference,
            caseFile.ClosedAt,
            caseFile.RetainUntil);
        var inventory = await WriteInventoryAsync(documents, cancellationToken);
        if (!inventory.IsSuccess)
        {
            return inventory.Error;
        }

        await WriteTextAsync(zip, entries, "inventory.csv", inventory.Value, cancellationToken);
        await WriteTextAsync(zip, entries, "inventory.json", JsonSerializer.SerializeToUtf8Bytes(new ArchiveInventoryDto(described, documents), Json), cancellationToken);

        var evidence = await db.CaseEvidence.AsNoTracking().FirstOrDefaultAsync(e => e.CaseFileId == caseFileId, cancellationToken);
        if (evidence is { Record: { } record, Inventory: { } covered })
        {
            await WriteTextAsync(zip, entries, "evidence/record.ers", record, cancellationToken);
            await WriteTextAsync(zip, entries, "evidence/objects.json", covered, cancellationToken);
            await WriteTextAsync(zip, entries, "evidence/README.txt", EvidenceReadme.Write(), cancellationToken);
        }

        // The manifest comes last and names everything before it.
        var manifest = new ArchiveManifestDto(FormatVersion, time.GetUtcNow(), described, documents.Count, [.. entries]);
        await WriteTextAsync(zip, entries, "manifest.json", JsonSerializer.SerializeToUtf8Bytes(manifest, Json), cancellationToken);
        await zip.DisposeAsync();
        return null;
    }

    /// <summary>
    /// The documents of a case in the order of the inventory: as they were filed, an annex after its main document.
    /// </summary>
    /// <param name="documents">The documents of the case.</param>
    /// <returns>The sorted documents.</returns>
    internal static IOrderedQueryable<Document> InOrder(IQueryable<Document> documents)
        => documents.OrderBy(static d => d.FiledAt).ThenBy(static d => d.PackageId ?? d.Id).ThenBy(static d => d.PackageOrder ?? 0).ThenBy(static d => d.Id);

    /// <summary>
    /// A name a file system takes: without the signs of a path, control characters and dots at its ends.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="otherwise">The name when nothing is left.</param>
    /// <returns>The safe name.</returns>
    internal static string SafeName(string name, string otherwise)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = new StringBuilder(name.Length);
        foreach (var character in name)
        {
            _ = text.Append(char.IsControl(character) || Forbidden.Contains(character) ? '_' : character);
        }

        var safe = text.ToString().Trim(' ', '.');
        if (safe.Length > NameMaxLength)
        {
            var extension = Path.GetExtension(safe);
            extension = extension.Length > 10 ? string.Empty : extension;
            var kept = NameMaxLength - extension.Length;
            kept -= char.IsHighSurrogate(safe[kept - 1]) ? 1 : 0;
            safe = string.Concat(safe.AsSpan(0, kept), extension);
        }

        return safe.Length == 0 ? otherwise : safe;
    }

    /// <summary>
    /// Writes an entry made in memory.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="entries">The entries written so far.</param>
    /// <param name="name">The name.</param>
    /// <param name="content">The content.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is written.</returns>
    private static async Task WriteTextAsync(ZipArchive zip, List<ArchiveEntryDto> entries, string name, byte[] content, CancellationToken cancellationToken)
    {
        await using (var target = await zip.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellationToken))
        {
            await target.WriteAsync(content, cancellationToken);
        }

        entries.Add(new ArchiveEntryDto(name, content.Length, Convert.ToHexStringLower(SHA256.HashData(content))));
    }

    /// <summary>
    /// Writes the inventory as a table.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The CSV file, or the refusal: the package must not become whole without it.</returns>
    private async Task<Result<byte[]>> WriteInventoryAsync(List<ArchiveDocumentDto> documents, CancellationToken cancellationToken)
    {
        ReportColumn[] columns =
        [
            new(Texts.T("№ з/п"), ReportColumnKind.Number),
            new(Texts.T("Номер"), ReportColumnKind.Code),
            new(Texts.T("Дата реєстрації"), ReportColumnKind.Day),
            new(Texts.T("Назва")),
            new(Texts.T("Вид документа")),
            new(Texts.T("Додаток до"), ReportColumnKind.Code),
            new(Texts.T("Файл"), ReportColumnKind.Code),
            new("SHA-256", ReportColumnKind.Code),
            new(Texts.T("Підписали")),
            new(Texts.T("Перевірка підписів")),
        ];
        var rows = documents.ConvertAll(static IReadOnlyList<object?> (d) =>
        [
            d.Position,
            d.RegistrationNumber,
            d.RegisteredOn,
            d.Title,
            d.TypeName,
            d.MainDocumentNumber,
            d.File,
            d.Sha256,
            string.Join("; ", d.Signatures.Select(static s => s.SignerName)),
            string.Join("; ", d.Signatures.Select(static s => s.Check.ToString())),
        ]);
        var written = await reports.WriteAsync(new ReportTable(Texts.T("Внутрішній опис"), columns, rows, []), ReportFormat.Csv, "inventory", cancellationToken);
        if (!written.IsSuccess)
        {
            return written.Error;
        }

        await using var content = written.Value.Content;
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, cancellationToken);
        return copy.ToArray();
    }

    /// <summary>
    /// Writes a document with its signatures and the protocol of their verification.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="entries">The entries written so far.</param>
    /// <param name="id">The document.</param>
    /// <param name="position">Its place in the inventory.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Its line of the inventory.</returns>
    private async Task<ArchiveDocumentDto> WriteDocumentAsync(ZipArchive zip, List<ArchiveEntryDto> entries, Guid id, int position, CancellationToken cancellationToken)
    {
        var document = await db.Documents.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(static d => new { d.RegistrationNumber, d.CreatedAt, d.Title, TypeName = d.DocumentType!.Name, d.DocumentType.IsBuiltIn, d.File })
            .SingleAsync(cancellationToken);
        var signatures = await db.DocumentSignatures.AsNoTracking()
            .Where(s => s.DocumentId == id)
            .OrderBy(static s => s.SignedAt)
            .ThenBy(static s => s.Id)
            .Select(static s => new { s.Id, s.Format, s.File })
            .ToListAsync(cancellationToken);
        var annulled = await db.Set<AnnulledSignature>().AsNoTracking()
            .Where(s => s.DocumentId == id)
            .OrderBy(static s => s.AnnulledAt)
            .ThenBy(static s => s.Id)
            .Select(static s => new { s.Format, s.File, s.SignedFile })
            .ToListAsync(cancellationToken);
        var received = await db.DocumentImports.AsNoTracking().Where(i => i.DocumentId == id).Select(static i => i.Container).FirstOrDefaultAsync(cancellationToken);
        var protocol = await verification.HandleAsync(new GetDocumentVerificationQuery(id), cancellationToken);
        if (!protocol.IsSuccess)
        {
            throw new InvalidOperationException("The user no longer sees a document of the case.");
        }

        var folder = string.Create(CultureInfo.InvariantCulture, $"documents/{position:0000}_{SafeName(document.RegistrationNumber ?? string.Empty, "document")}");
        var name = $"{folder}/{SafeName(document.File.FileName, "document")}";
        await CopyAsync(zip, entries, name, document.File, cancellationToken);
        for (var index = 0; index < signatures.Count; index++)
        {
            var signature = signatures[index];
            var entry = SafeName(SignedFileName.For(document.File.FileName, signature.Format), "signature");
            await CopyAsync(zip, entries, string.Create(CultureInfo.InvariantCulture, $"{folder}/signatures/{index + 1:00}_{entry}"), signature.File, cancellationToken);
        }

        await WriteCopiesAsync(zip, entries, id, folder, document.File.FileName, [.. signatures.Select(static s => s.Id)], cancellationToken);
        for (var index = 0; index < annulled.Count; index++)
        {
            var signature = annulled[index];
            var place = string.Create(CultureInfo.InvariantCulture, $"{folder}/annulled/{index + 1:00}");
            await CopyAsync(zip, entries, $"{place}/signature_{SafeName(SignedFileName.For(signature.SignedFile.FileName, signature.Format), "signature")}", signature.File, cancellationToken);
            await CopyAsync(zip, entries, $"{place}/document_{SafeName(signature.SignedFile.FileName, "document")}", signature.SignedFile, cancellationToken);
        }

        // The file an imported document was received in holds its signatures, and the evidence record covers it.
        if (received is not null && !string.Equals(received.StorageKey, document.File.StorageKey, StringComparison.Ordinal))
        {
            await CopyAsync(zip, entries, $"{folder}/received/{SafeName(received.FileName, "received")}", received, cancellationToken);
        }

        await WriteTextAsync(zip, entries, $"{folder}/verification.json", JsonSerializer.SerializeToUtf8Bytes(protocol.Value, Json), cancellationToken);
        return new ArchiveDocumentDto(
            position,
            document.RegistrationNumber,
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(document.CreatedAt, KyivTime.Zone).DateTime),
            document.Title,
            DocumentTypeNames.Display(document.TypeName, document.IsBuiltIn),
            protocol.Value.MainDocumentNumber,
            name,
            document.File.Sha256,
            [.. protocol.Value.Signatures.Select(static s => new ArchiveSignatureDto(s.UserName, s.ActedFor, s.SignedAt, s.Level, s.Check, s.SignedFileSha256))]);
    }

    /// <summary>
    /// Writes the long-term copies of a document under <c>long-term/</c>, each under the number of its signature, with a description
    /// of their time-stamps. A damaged copy is left out: it is made again of the original, which the package holds.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="entries">The entries written so far.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="folder">Its folder in the package.</param>
    /// <param name="fileName">The name of its file.</param>
    /// <param name="signatureIds">Its signatures in the order of the package.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when they are written.</returns>
    private async Task WriteCopiesAsync(ZipArchive zip, List<ArchiveEntryDto> entries, Guid documentId, string folder, string fileName, List<Guid> signatureIds, CancellationToken cancellationToken)
    {
        var copies = await db.LongTermCopies.AsNoTracking().Where(c => c.DocumentId == documentId && c.StorageKey != null && c.DamagedAt == null).ToListAsync(cancellationToken);
        var described = new List<ArchiveLongTermCopyDto>();
        foreach (var copy in copies.OrderBy(c => signatureIds.IndexOf(c.SignatureId)))
        {
            var version = copy.Current!;
            var file = new StoredFile("copy", "application/octet-stream", version.Size, version.Sha256, version.StorageKey);
            if (!await IsWholeAsync(file, cancellationToken))
            {
                continue;
            }

            var entry = SafeName(SignedFileName.For(fileName, copy.Format), "signature");
            var name = string.Create(CultureInfo.InvariantCulture, $"{folder}/long-term/{signatureIds.IndexOf(copy.SignatureId) + 1:00}_{entry}");
            await CopyAsync(zip, entries, name, file, cancellationToken);
            var stamps = await db.LongTermCopyStamps.AsNoTracking().Where(s => s.CopyId == copy.Id).OrderBy(static s => s.Number).ToListAsync(cancellationToken);
            described.Add(new ArchiveLongTermCopyDto(
                name,
                copy.Format,
                copy.SourceSha256,
                version.Sha256,
                copy.StampCount,
                stamps.ConvertAll(static s => new ArchiveLongTermStampDto(s.StampedAt, s.Authority, s.AuthoritySerial, s.Digest, s.SourceSha256, s.ResultSha256))));
        }

        if (described.Count > 0)
        {
            await WriteTextAsync(zip, entries, $"{folder}/long-term/copies.json", JsonSerializer.SerializeToUtf8Bytes(described, Json), cancellationToken);
        }
    }

    /// <summary>
    /// Whether a stored long-term copy is the one that was kept.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it is.</returns>
    private async Task<bool> IsWholeAsync(StoredFile file, CancellationToken cancellationToken)
    {
        try
        {
            await using var source = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
            return string.Equals(Convert.ToHexStringLower(await SHA256.HashDataAsync(source, cancellationToken)), file.Sha256, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException or CryptographicException or InvalidDataException or EndOfStreamException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies a stored file and compares it with what was registered.
    /// </summary>
    /// <param name="zip">The package.</param>
    /// <param name="entries">The entries written so far.</param>
    /// <param name="name">The name of the entry.</param>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when it is written.</returns>
    /// <exception cref="InvalidDataException">The stored file is not the registered one.</exception>
    private async Task CopyAsync(ZipArchive zip, List<ArchiveEntryDto> entries, string name, StoredFile file, CancellationToken cancellationToken)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            await using var source = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
            await using var target = await zip.CreateEntry(name, CompressionLevel.Fastest).OpenAsync(cancellationToken);
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                hash.AppendData(buffer, 0, read);
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                size += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        var digest = Convert.ToHexStringLower(hash.GetHashAndReset());
        if (!string.Equals(digest, file.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("A stored file of the case is not the registered one.");
        }

        entries.Add(new ArchiveEntryDto(name, size, digest));
    }
}
