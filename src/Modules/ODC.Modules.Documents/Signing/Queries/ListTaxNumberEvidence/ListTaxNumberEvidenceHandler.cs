using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;

/// <summary>
/// Lists the evidence of an account's confirmed taxpayer numbers, newest first, for a platform administrator (review
/// R2-V03), and audits the reading in the platform's trail (<see cref="AuditActions.TaxNumberEvidenceRead"/>): the
/// statements name the number, so whoever read them is on record.
/// </summary>
/// <param name="master">The master database (the accounts and the evidence).</param>
/// <param name="audit">The audit trail.</param>
internal sealed class ListTaxNumberEvidenceHandler(MasterDbContext master, IAuditLogger audit)
    : IRequestHandler<ListTaxNumberEvidenceQuery, Result<IReadOnlyList<TaxNumberEvidenceDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<TaxNumberEvidenceDto>>> HandleAsync(ListTaxNumberEvidenceQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = request.UserId;
        if (!await master.Users.AsNoTracking().AnyAsync(u => u.Id == userId, cancellationToken))
        {
            return Error.NotFound(Texts.T("Користувача не знайдено."));
        }

        var rows = await master.Set<TaxNumberConfirmation>().AsNoTracking()
            .Where(c => c.UserId == userId)
            .OrderByDescending(static c => c.ConfirmedAt)
            .ThenBy(static c => c.Id)
            .Select(static c => new { c.Id, c.ConfirmedAt, c.CertificateIssuer, c.CertificateSerialNumber, c.Statement })
            .ToListAsync(cancellationToken);
        audit.Add(AuditActions.TaxNumberEvidenceRead, nameof(User), userId.ToString(), $"Переглянуто підписані заяви про РНОКПП: {rows.Count}", AuditTrail.Platform);
        await master.SaveChangesAsync(cancellationToken);
        return rows.Select(static r => new TaxNumberEvidenceDto(r.Id, r.ConfirmedAt, r.CertificateIssuer, r.CertificateSerialNumber, Encoding.UTF8.GetString(r.Statement))).ToList();
    }
}
