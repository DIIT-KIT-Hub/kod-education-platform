using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Services;

/// <summary>
/// Records that a person acknowledged a document in a round. The row of the round is locked meanwhile, so that exactly one of
/// the last two people completes it. A second request changes nothing and succeeds.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">The shared document rules (who sees a document).</param>
/// <param name="visibility">Whether the user is a guest.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="domainEvents">Tells that the notification is answered.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class AcquaintanceRecorder(
    OrganizationDbContext db,
    DocumentService desk,
    DocumentVisibility visibility,
    IAuditLogger audit,
    DomainEvents domainEvents,
    TimeProvider timeProvider)
{
    /// <summary>
    /// The error code of an acknowledgement a round wants signed.
    /// </summary>
    public const string SignatureRequiredCode = "acquaintance_signature_required";

    /// <summary>
    /// The refusal of a person who was shown another file.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error DocumentChanged()
        => Error.Conflict(Texts.T("Файл документа не той, який Ви переглянули. Відкрийте документ ще раз."), RouteDecisions.DocumentChangedCode);

    /// <summary>
    /// Finds the place of a person in a round of a document they see.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they are in it.</returns>
    public async Task<bool> IsAskedAsync(Guid documentId, Guid roundId, Guid userId, CancellationToken cancellationToken)
        => !visibility.IsGuest
            && await desk.IsVisibleAsync(documentId, cancellationToken)
            && await db.AcquaintanceEntries.AsNoTracking().AnyAsync(e => e.RoundId == roundId && e.DocumentId == documentId && e.MemberId == userId, cancellationToken);

    /// <summary>
    /// Records the acknowledgement.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="userId">The person.</param>
    /// <param name="fileSha256">The digest of the file they were shown.</param>
    /// <param name="evidence">Their verified signature of the statement, when they signed one.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> AcknowledgeAsync(Guid documentId, Guid roundId, Guid userId, string fileSha256, VerifiedStatement? evidence, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileSha256);

        // Somebody who does not see the document, or is not in the round, learns nothing of either.
        if (!await IsAskedAsync(documentId, roundId, userId, cancellationToken))
        {
            return DocumentService.NotFound();
        }

        var result = await DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync(
            db,
            ct => RecordAsync(documentId, roundId, userId, fileSha256, evidence, ct),
            cancellationToken));
        if (result.IsSuccess)
        {
            domainEvents.Raise(new ItemSeen(userId, roundId));
        }

        return result;
    }

    /// <summary>
    /// Records the acknowledgement in the transaction.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="userId">The person.</param>
    /// <param name="fileSha256">The digest they were shown.</param>
    /// <param name="evidence">The verified signature.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private async Task<Result> RecordAsync(Guid documentId, Guid roundId, Guid userId, string fileSha256, VerifiedStatement? evidence, CancellationToken cancellationToken)
    {
        // The strategy may run the body again after a failure of the connection: nothing of the time before counts.
        db.DiscardChanges();
        audit.Discard();
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM acquaintance_rounds WHERE id = {roundId} FOR UPDATE", cancellationToken);
        var round = await db.AcquaintanceRounds.FirstOrDefaultAsync(r => r.Id == roundId && r.DocumentId == documentId, cancellationToken);
        var entry = await db.AcquaintanceEntries.FirstOrDefaultAsync(e => e.RoundId == roundId && e.MemberId == userId, cancellationToken);
        var document = await db.Documents.AsNoTracking().IgnoreAutoIncludes().FirstOrDefaultAsync(d => d.Id == documentId, cancellationToken);
        if (round is null || entry is null || document is null)
        {
            return DocumentService.NotFound();
        }

        if (entry.State == AcquaintanceEntryState.Acknowledged)
        {
            return Result.Success();
        }

        if (round.State != AcquaintanceRoundState.Open)
        {
            return AcquaintanceDesk.Closed();
        }

        if (document.Status is not (DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Archived) || !document.IsFile(fileSha256))
        {
            return DocumentChanged();
        }

        if (round.RequiresSignature && evidence is null)
        {
            return Error.Conflict(Texts.T("Це ознайомлення потрібно засвідчити підписом."), SignatureRequiredCode);
        }

        if (evidence is not null && evidence.Statement.EntryId != entry.Id)
        {
            return AcquaintanceStatements.Invalid();
        }

        var now = timeProvider.GetUtcNow();
        entry.Acknowledge(document.File.Sha256, now);
        if (evidence is not null)
        {
            db.AcquaintanceSignatures.Add(new AcquaintanceSignature(
                entry.Id,
                evidence.Statement.Text,
                evidence.Signature,
                evidence.Certificate.IssuerName,
                evidence.Certificate.SerialNumber,
                now));
        }

        if (!await db.AcquaintanceEntries.AnyAsync(e => e.RoundId == roundId && e.State == AcquaintanceEntryState.Pending && e.Id != entry.Id, cancellationToken))
        {
            round.Complete(now);
        }

        audit.Add(AuditActions.DocumentAcquainted, nameof(Document), documentId.ToString(), document.RegistrationNumber);
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
