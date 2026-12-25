using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Resolutions.Queries.DownloadResolutionSignature;

/// <summary>
/// Reads the signature file for whoever reads the resolution. A certificate names its holder, so every download is audited.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who reads the resolution.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class DownloadResolutionSignatureHandler(OrganizationDbContext db, ResolutionDesk desk, IAuditLogger audit)
    : IRequestHandler<DownloadResolutionSignatureQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(DownloadResolutionSignatureQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await desk.FindAsync(request.Id, cancellationToken) is not (var view, _))
        {
            return ResolutionDesk.NotFound();
        }

        var evidence = await db.ResolutionSignatures.AsNoTracking()
            .Where(s => s.Id == request.SignatureId && s.ResolutionId == request.Id)
            .Select(static s => new { s.Signature, s.SignedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (evidence is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        var document = view.Document;
        audit.Add(AuditActions.ResolutionSignatureDownloaded, nameof(Document), document.Id.ToString(), $"{document.RegistrationNumber}; підпис доручення {request.Id}");
        await db.SaveChangesAsync(cancellationToken);
        var name = string.Create(CultureInfo.InvariantCulture, $"resolution-{evidence.SignedAt.UtcDateTime:yyyyMMdd-HHmmss}.p7s");
        return new DownloadableFile(new MemoryStream(evidence.Signature, writable: false), name, "application/pkcs7-signature");
    }
}
