using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Import.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Import.Commands.RecheckImport;

/// <summary>
/// Handles <see cref="RecheckImportCommand"/>: the kept file is inspected like a new one. When it cannot be checked now, the
/// verdicts stay as they were; so do an earlier conclusion by the trusted lists of the EU and its reports when that check cannot be
/// made.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="imports">Finds the import.</param>
/// <param name="desk">The document rules.</param>
/// <param name="importer">Inspects the file.</param>
/// <param name="european">Has signatures checked by the trusted lists of the EU.</param>
/// <param name="files">The clean-up of the files.</param>
/// <param name="storage">The private storage.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RecheckImportHandler(
    OrganizationDbContext db,
    DocumentImports imports,
    DocumentService desk,
    SignedDocumentImporter importer,
    EuropeanChecks european,
    DocumentFiles files,
    IFileStorage storage,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<RecheckImportCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(RecheckImportCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await imports.FindAsync(request.Id, isTracked: true, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var import = found.Value;
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstAsync(d => d.Id == import.DocumentId, cancellationToken);
        if (!await desk.MayManageAsync(document, cancellationToken))
        {
            return Error.Forbidden();
        }

        var now = timeProvider.GetUtcNow();
        var isBeside = import.Format is SignatureFormat.CAdES or SignatureFormat.XAdES;
        var original = isBeside ? new InspectedFile(document.File.FileName, await ReadAsync(document.File, cancellationToken)) : null;
        var container = new SignedContainer(import.Container.FileName, await ReadAsync(import.Container, cancellationToken), original, now);
        var inspected = await importer.InspectAsync(container, cancellationToken);
        if (!inspected.IsSuccess)
        {
            return inspected.Error;
        }

        var check = await european.CheckAsync(container, inspected.Value.Signatures, cancellationToken);
        var stored = new List<string>();
        IReadOnlyList<string> former = [];
        try
        {
            return await DomainErrors.RunGuardedAsync(async () =>
            {
                var reports = await european.StoreAsync(check, stored, cancellationToken);
                var before = SignedDocumentImporter.Count(import.Signatures.Select(static s => s.Verdict));
                import.Record(inspected.Value.Signatures, now);
                var replaced = check.ApplyTo(import, reports, now);
                var after = SignedDocumentImporter.Count(import.Signatures.Select(static s => s.Verdict));
                audit.Add(AuditActions.DocumentImportRechecked, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber}: {before} → {after}{EuropeanChecks.Describe(import)}");
                await db.SaveChangesAsync(cancellationToken);
                former = replaced;
                return Result.Success();
            });
        }
        finally
        {
            // What no row names goes: the reports replaced, or the new ones of a save that failed. The rows are asked first.
            await files.DeleteUnnamedAsync([.. former, .. stored]);
        }
    }

    /// <summary>
    /// Reads a kept file whole.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The bytes.</returns>
    private async Task<byte[]> ReadAsync(StoredFile file, CancellationToken cancellationToken)
    {
        await using var stream = await storage.OpenReadAsync(file.StorageKey, cancellationToken);
        var bytes = new byte[file.Size];
        await stream.ReadExactlyAsync(bytes, cancellationToken);
        return bytes;
    }
}
