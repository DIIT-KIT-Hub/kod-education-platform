using System.Globalization;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Persistence;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;

/// <summary>
/// Expands the choice into people and saves the round with all of them at once.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="desk">Who keeps the rounds of a document.</param>
/// <param name="recipients">Expands the choice.</param>
/// <param name="audit">The audit logger.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class StartAcquaintanceHandler(
    OrganizationDbContext db,
    ICurrentUser currentUser,
    AcquaintanceDesk desk,
    AcquaintanceRecipients recipients,
    IAuditLogger audit,
    TimeProvider timeProvider) : IRequestHandler<StartAcquaintanceCommand, Result<Guid>>
{
    /// <summary>
    /// The error code of a document whose route has not ended.
    /// </summary>
    internal const string NotCompletedCode = "acquaintance_not_completed";

    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(StartAcquaintanceCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var found = await desk.FindDocumentAsync(request.DocumentId, cancellationToken);
        if (!found.IsSuccess)
        {
            return found.Error;
        }

        var document = found.Value;
        if (document.Status is not (DocumentStatus.Signed or DocumentStatus.Approved))
        {
            return Error.Conflict(Texts.T("Ознайомлювати можна лише з підписаним або погодженим документом."), NotCompletedCode);
        }

        return await DomainErrors.RunGuardedAsync<Guid>(async () =>
        {
            var now = timeProvider.GetUtcNow();
            var round = new AcquaintanceRound(document.Id, me, request.DueDay, request.Note, request.RequiresSignature, now);
            if (await recipients.RememberAsync(round, request.Recipients, cancellationToken) is { } refusal)
            {
                return refusal;
            }

            var people = (await recipients.ExpandAsync(document, request.Recipients, request.RequiresSignature, null, cancellationToken)).People;
            if (people.Count > AcquaintanceRound.MaxRecipients)
            {
                return Error.Validation(
                    Texts.T("Обрано {0} людей, а в одному ознайомленні може бути щонайбільше {1}. Розділіть їх на кілька ознайомлень.", people.Count, AcquaintanceRound.MaxRecipients),
                    AcquaintanceRecipients.TooManyCode);
            }

            db.AcquaintanceRounds.Add(round);
            await recipients.AddAsync(round, people, 0, now, cancellationToken);
            audit.Add(
                AuditActions.AcquaintanceStarted,
                nameof(Document),
                document.Id.ToString(),
                string.Create(CultureInfo.InvariantCulture, $"{document.RegistrationNumber}; осіб: {people.Count}"));
            await db.SaveChangesAsync(cancellationToken);
            return round.Id;
        });
    }
}
