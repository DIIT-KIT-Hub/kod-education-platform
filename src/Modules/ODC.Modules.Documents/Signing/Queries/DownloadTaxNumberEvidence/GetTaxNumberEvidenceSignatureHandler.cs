using System.Globalization;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;

/// <summary>
/// Opens the signature file of one confirmation of the account's taxpayer number and audits the download in the
/// platform's trail (<see cref="AuditActions.TaxNumberEvidenceRead"/>; review R2-V03).
/// </summary>
/// <param name="master">The master database (the evidence).</param>
/// <param name="audit">The audit trail.</param>
internal sealed class GetTaxNumberEvidenceSignatureHandler(MasterDbContext master, IAuditLogger audit)
    : IRequestHandler<GetTaxNumberEvidenceSignatureQuery, Result<DownloadableFile>>
{
    /// <inheritdoc />
    public async Task<Result<DownloadableFile>> HandleAsync(GetTaxNumberEvidenceSignatureQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var evidence = await master.Set<TaxNumberConfirmation>().AsNoTracking()
            .Where(c => c.Id == request.Id && c.UserId == request.UserId)
            .Select(static c => new { c.Signature, c.ConfirmedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (evidence is null)
        {
            return Error.NotFound(Texts.T("Файл не знайдено."));
        }

        audit.Add(AuditActions.TaxNumberEvidenceRead, nameof(User), request.UserId.ToString(), $"Завантажено підпис заяви про РНОКПП {request.Id}", AuditTrail.Platform);
        await master.SaveChangesAsync(cancellationToken);
        var name = string.Create(CultureInfo.InvariantCulture, $"tax-number-statement-{evidence.ConfirmedAt.UtcDateTime:yyyyMMdd-HHmmss}.p7s");
        return new DownloadableFile(new MemoryStream(evidence.Signature, writable: false), name, "application/pkcs7-signature");
    }
}
