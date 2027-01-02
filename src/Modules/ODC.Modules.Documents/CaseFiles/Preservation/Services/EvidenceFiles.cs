using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;
using ODC.Modules.Documents.Documents.Import.Persistence;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// The files of a case an evidence record covers (scoped): each document, each signature that counts and each received file
/// of an import, every stored file once. Annulled signatures count for nothing and are left out. The
/// long-term copies are left out on purpose, though <c>DestroyedFiles</c> knows them: a copy changes at every renewal, while the
/// record covers what stays as it was; the copy carries time-stamps of its own. So are the reports about an import by the trusted
/// lists of the EU: a later check replaces them, and the received file they speak of is covered.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="storage">The private files.</param>
internal sealed class EvidenceFiles(OrganizationDbContext db, IFileStorage storage)
{
    /// <summary>
    /// The name of the format of the list.
    /// </summary>
    public const string InventoryFormat = "odc-evidence-files/1";

    /// <summary>
    /// How many bytes are read at once.
    /// </summary>
    private const int BufferSize = 81920;

    /// <summary>
    /// How the list is written: readable, Ukrainian letters as they are (it is never shown as HTML).
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Lists the files of a closed case.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The files, and the list of them the record covers too.</returns>
    public async Task<(List<CaseEvidenceFile> Files, byte[] Inventory)> ListAsync(CaseFile caseFile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(caseFile);
        var id = caseFile.Id;
        var documents = await db.Documents.AsNoTracking()
            .Where(d => d.CaseFileId == id)
            .Select(static d => new { d.Id, d.RegistrationNumber, d.File })
            .ToListAsync(cancellationToken);
        var numbers = documents.ToDictionary(static d => d.Id, static d => d.RegistrationNumber);
        var ids = numbers.Keys.ToList();
        var signatures = await db.DocumentSignatures.AsNoTracking()
            .Where(s => ids.Contains(s.DocumentId))
            .Select(static s => new { s.DocumentId, s.File, s.Format, s.Level, s.SignedAt, s.Check, s.SignedFileSha256, s.Certificate.IssuerName, s.Certificate.SerialNumber })
            .ToListAsync(cancellationToken);
        var received = await db.DocumentImports.AsNoTracking()
            .Where(i => ids.Contains(i.DocumentId))
            .Select(static i => new { i.DocumentId, i.Container })
            .ToListAsync(cancellationToken);

        List<(string StorageKey, EvidenceInventoryFileDto Line)> found = new(documents.Count + signatures.Count + received.Count);
        foreach (var document in documents)
        {
            var file = document.File;
            found.Add((file.StorageKey, new EvidenceInventoryFileDto(EvidenceObjectKind.Document, document.Id, document.RegistrationNumber, file.Sha256, file.Size, null)));
        }

        foreach (var signature in signatures)
        {
            var file = signature.File;
            var described = new EvidenceInventorySignatureDto(
                signature.Format,
                signature.Level,
                signature.SignedAt,
                signature.Check,
                signature.SignedFileSha256,
                signature.IssuerName,
                signature.SerialNumber);
            found.Add((file.StorageKey, new EvidenceInventoryFileDto(EvidenceObjectKind.Signature, signature.DocumentId, numbers[signature.DocumentId], file.Sha256, file.Size, described)));
        }

        foreach (var container in received)
        {
            var file = container.Container;
            found.Add((file.StorageKey, new EvidenceInventoryFileDto(EvidenceObjectKind.Received, container.DocumentId, numbers[container.DocumentId], file.Sha256, file.Size, null)));
        }

        var lines = found
            .DistinctBy(static f => f.StorageKey, StringComparer.Ordinal)
            .OrderBy(static f => f.Line.DocumentNumber, StringComparer.Ordinal)
            .ThenBy(static f => f.Line.DocumentId)
            .ThenBy(static f => f.Line.Kind)
            .ThenBy(static f => f.Line.Sha256, StringComparer.Ordinal)
            .ToList();
        var files = lines.ConvertAll(f => new CaseEvidenceFile(id, f.Line.DocumentId, f.Line.Kind, f.StorageKey, f.Line.Sha256));
        var inventory = new EvidenceInventoryDto(InventoryFormat, caseFile.Year, caseFile.Index, lines.ConvertAll(static f => f.Line));
        return (files, JsonSerializer.SerializeToUtf8Bytes(inventory, Json));
    }

    /// <summary>
    /// Reads a stored file once, compares it with the registered SHA-256 and computes the digests asked for.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="digests">The digests to compute.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What was read. A storage that does not answer throws: whether the file is whole is not known then.</returns>
    public async Task<EvidenceFileRead> ReadAsync(CaseEvidenceFile file, IReadOnlyCollection<EvidenceDigest> digests, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(digests);
        var hashes = digests.Append(EvidenceDigest.Sha256).Distinct().ToDictionary(static d => d, static d => IncrementalHash.CreateHash(EvidenceDigests.NameOf(d)));
        try
        {
            await using var source = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                foreach (var hash in hashes.Values)
                {
                    hash.AppendData(buffer, 0, read);
                }
            }

            var found = hashes.ToDictionary(static h => h.Key, static h => h.Value.GetHashAndReset());
            var isWhole = string.Equals(Convert.ToHexStringLower(found[EvidenceDigest.Sha256]), file.Sha256, StringComparison.OrdinalIgnoreCase);
            return new EvidenceFileRead(file, IsMissing: false, isWhole ? found : null);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return new EvidenceFileRead(file, IsMissing: true, null);
        }
        catch (Exception exception) when (exception is CryptographicException or InvalidDataException or EndOfStreamException)
        {
            return new EvidenceFileRead(file, IsMissing: false, null);
        }
        finally
        {
            foreach (var hash in hashes.Values)
            {
                hash.Dispose();
            }
        }
    }
}
