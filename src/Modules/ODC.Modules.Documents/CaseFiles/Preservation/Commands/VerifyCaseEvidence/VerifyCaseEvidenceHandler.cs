using System.Security.Cryptography.X509Certificates;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Preservation.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Services;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;

/// <summary>
/// Verifies the record and writes the outcome into the audit trail.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared rules of the cases.</param>
/// <param name="verifier">Verifies the record.</param>
/// <param name="time">The clock.</param>
internal sealed class VerifyCaseEvidenceHandler(OrganizationDbContext db, CaseFileDesk desk, EvidenceVerifier verifier, TimeProvider time)
    : IRequestHandler<VerifyCaseEvidenceCommand, Result<CaseEvidenceCheckDto>>
{
    /// <summary>
    /// The error code of a case without an evidence record.
    /// </summary>
    public const string MissingCode = "evidence_missing";

    /// <inheritdoc />
    public async Task<Result<CaseEvidenceCheckDto>> HandleAsync(VerifyCaseEvidenceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await desk.FindKeptAsync(request.Id, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var caseFile = found.Value;
        var evidence = await db.CaseEvidence.AsNoTracking().FirstOrDefaultAsync(e => e.CaseFileId == caseFile.Id, cancellationToken);
        if (evidence?.Record is null || caseFile.State is not (CaseFileState.Closed or CaseFileState.Transferred))
        {
            return Error.Conflict(Texts.T("Свідчення збереження цієї справи ще немає."), MissingCode);
        }

        var outcome = await verifier.VerifyAsync(evidence, cancellationToken);
        var number = outcome.DocumentId is { } documentId
            ? await db.Documents.Where(d => d.Id == documentId).Select(static d => d.RegistrationNumber).FirstOrDefaultAsync(cancellationToken)
            : null;
        desk.Record(AuditActions.CaseEvidenceVerified, caseFile, outcome.Problem?.ToString() ?? "OK");
        await db.SaveChangesAsync(cancellationToken);
        List<EvidenceStampDto> stamps = [.. outcome.Stamps.Select(DtoOf)];
        return new CaseEvidenceCheckDto(outcome.Problem is null, outcome.Problem, number, time.GetUtcNow(), evidence.FileCount, stamps);
    }

    /// <summary>
    /// Describes a stamp.
    /// </summary>
    /// <param name="found">The verified stamp.</param>
    /// <returns>The answer's line.</returns>
    private static EvidenceStampDto DtoOf(EvidenceStampFound found)
    {
        var authority = found.Stamp.Authority;
        var name = authority.GetNameInfo(X509NameType.SimpleName, forIssuer: false);
        return new EvidenceStampDto(found.Stamp.At.ToUniversalTime(), name, new DateTimeOffset(authority.NotAfter).ToUniversalTime(), found.Digest, found.IsNewTree);
    }
}
