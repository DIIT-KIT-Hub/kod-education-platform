using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Options;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Persistence;
using ODC.Modules.Documents.CaseFiles.Preservation.Copies.Services;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Copies.Queries.GetLongTermCopies;

/// <summary>
/// Reads the copies. A guest is told of the copies alone, never of the case or of what failed.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="documents">Which documents the user sees.</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="desk">Which cases the user sees.</param>
/// <param name="schedule">Which cases get copies.</param>
/// <param name="options">The settings.</param>
/// <param name="time">The clock.</param>
internal sealed class GetLongTermCopiesHandler(
    OrganizationDbContext db,
    DocumentService documents,
    DocumentVisibility visibility,
    CaseFileDesk desk,
    LongTermCopySchedule schedule,
    IOptions<LongTermCopyOptions> options,
    TimeProvider time) : IRequestHandler<GetLongTermCopiesQuery, Result<DocumentLongTermCopiesDto>>
{
    /// <inheritdoc />
    public async Task<Result<DocumentLongTermCopiesDto>> HandleAsync(GetLongTermCopiesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var id = request.DocumentId;
        if (!await documents.IsVisibleAsync(id, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var isGuest = visibility.IsGuest;
        var rows = await db.LongTermCopies.AsNoTracking()
            .Where(c => c.DocumentId == id && (!isGuest || c.StorageKey != null))
            .OrderBy(static c => c.Id)
            .ToListAsync(cancellationToken);
        var copies = rows.ConvertAll(c => new LongTermCopyDto(
            c.SignatureId,
            c.Format,
            c.SourceSha256,
            c.Sha256,
            c.Size,
            c.StampCount,
            c.LastStampedAt,
            c.Authority,
            c.AuthorityValidUntil,
            c.RenewAt,
            isGuest ? null : c.Failure,
            isGuest ? null : c.FailedAt,
            c.DamagedAt is not null));
        var absence = isGuest || copies.Count > 0 ? null : await ExplainAsync(id, cancellationToken);
        return new DocumentLongTermCopiesDto(absence, copies);
    }

    /// <summary>
    /// Tells what of a case keeps its documents without copies.
    /// </summary>
    /// <param name="caseFile">The case.</param>
    /// <param name="isExtended">Whether its files get copies (<see cref="LongTermCopySchedule.Cases"/>).</param>
    /// <returns>The reason.</returns>
    private static LongTermCopyAbsence OfCase(CaseFile caseFile, bool isExtended) => caseFile switch
    {
        { State: CaseFileState.Open } => LongTermCopyAbsence.CaseNotClosed,
        _ when !isExtended => LongTermCopyAbsence.CaseInDestruction,
        { RetentionKind: not CaseRetentionKind.Permanent, RetainUntil: null } => LongTermCopyAbsence.RetentionUndecided,
        _ => LongTermCopyAbsence.Pending,
    };

    /// <summary>
    /// Tells why a document has no copy.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The reason, or <see langword="null"/> when it is about a case the user does not see.</returns>
    private async Task<LongTermCopyAbsence?> ExplainAsync(Guid id, CancellationToken cancellationToken)
    {
        if (!options.Value.Enabled)
        {
            return LongTermCopyAbsence.Off;
        }

        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().Where(d => d.Id == id).Select(static d => new { d.Origin, d.CaseFileId }).FirstAsync(cancellationToken);
        if (document.Origin == DocumentOrigin.Imported)
        {
            return LongTermCopyAbsence.Imported;
        }

        var formats = await db.DocumentSignatures.AsNoTracking()
            .Where(s => s.DocumentId == id && s.Check == SignatureCheck.Server)
            .Select(static s => new { s.Format, s.Level })
            .Distinct()
            .ToListAsync(cancellationToken);
        if (formats.Count == 0)
        {
            return LongTermCopyAbsence.NotSigned;
        }

        if (LongTermCopySettings.FormatsOf(options.Value) is not { } extended
            || !formats.Exists(s => extended.Contains(s.Format) && LongTermCopySettings.HasBuilder(s.Format, s.Level)))
        {
            return LongTermCopyAbsence.FormatNotSupported;
        }

        var caseFile = document.CaseFileId is { } filedInto ? await db.CaseFiles.AsNoTracking().FirstOrDefaultAsync(c => c.Id == filedInto, cancellationToken) : null;
        if (caseFile is null)
        {
            return LongTermCopyAbsence.CaseNotClosed;
        }

        return (await desk.GetViewScopeAsync(cancellationToken)).Contains(caseFile.OrganizationUnitId)
            ? OfCase(caseFile, await schedule.Cases(time.GetUtcNow()).AnyAsync(c => c.Id == caseFile.Id, cancellationToken))
            : null;
    }
}
