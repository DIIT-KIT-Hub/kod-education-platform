using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.DownloadAcquaintanceSignature;

/// <summary>
/// Reads the signature file for whoever keeps the rounds of the document. A certificate names its holder, so every download
/// is audited.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DownloadAcquaintanceSignatureHandler(OrganizationDbContext db, AcquaintanceDesk desk, IAuditLogger audit)
    : IRequestHandler<DownloadAcquaintanceSignatureQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadAcquaintanceSignatureQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindRoundAsync(request.DocumentId, request.RoundId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var evidence = await db.AcquaintanceEntries.AsNoTracking()
            .Where(e => e.Id == request.EntryId && e.RoundId == request.RoundId && e.Signature != null)
            .Select(static e => new { e.Signature!.Signature, e.Signature.SignedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (evidence is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var document = found.Value.Document;
        audit.Add(AuditActions.AcquaintanceExported, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber}; підпис ознайомлення {request.EntryId}");
        await db.SaveChangesAsync(cancellationToken);
        var name = string.Create(CultureInfo.InvariantCulture, $"acquaintance-{evidence.SignedAt.UtcDateTime:yyyyMMdd-HHmmss}.p7s");
        return new DownloadableFile(new MemoryStream(evidence.Signature, writable: false), name, "application/pkcs7-signature");
    }
}
