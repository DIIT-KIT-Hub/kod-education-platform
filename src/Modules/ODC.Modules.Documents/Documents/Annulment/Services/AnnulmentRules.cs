using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.Documents.Annulment.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Annulment.Services;

/// <summary>
/// What must hold for the annulment of a document to begin (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="desk">Who may take part in a route.</param>
/// <param name="options">The settings.</param>
internal sealed class AnnulmentRules(OrganizationDbContext db, DocumentService desk, IOptions<AnnulmentOptions> options)
{
    /// <summary>
    /// The error code of a document whose parties are deciding on an act already.
    /// </summary>
    public const string InProgressCode = "annulment_in_progress";

    /// <summary>
    /// The error code of a document some party of which can no longer decide.
    /// </summary>
    public const string PartiesUnavailableCode = "annulment_parties_unavailable";

    /// <summary>
    /// The error code of a document that has had as many acts as it may.
    /// </summary>
    public const string LimitCode = "annulment_limit";

    /// <summary>
    /// Checks the document itself: its state, the acts it has had and the case it lies in.
    /// </summary>
    /// <param name="document">The main document.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckDocumentAsync(Document document, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (CheckState(document) is { } refused)
        {
            return refused;
        }

        var limit = options.Value.AttemptsPerDocument;
        if (await db.Documents.CountAsync(d => d.AnnulsDocumentId == document.Id, cancellationToken) >= limit)
        {
            return Error.Conflict(Texts.T("Сторони вже розглянули найбільшу дозволену кількість актів про анулювання цього документа: {0}.", limit), LimitCode);
        }

        // The documents of such a case are about to be destroyed, or being destroyed: nothing new begins with them.
        return document.CaseFileId is { } caseFileId && await db.CaseFiles.AnyAsync(c => c.Id == caseFileId && c.DestructionActId != null, cancellationToken)
            ? Error.Conflict(Texts.T("Справу з цим документом внесено до акта про знищення, тому анулювати документ не можна."))
            : null;
    }

    /// <summary>
    /// Checks that every party can still decide: works here or elsewhere in the cabinet and may do what the act asks. A person
    /// who left the organization after they had decided does not come back by an act: nobody but a member lets them in again.
    /// </summary>
    /// <param name="document">The document with its route and the people on it.</param>
    /// <param name="parties">Its parties (<see cref="Document.FindParties"/>).</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal naming those who cannot, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckPartiesAsync(Document document, IReadOnlyList<RouteParticipant> parties, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(parties);
        if (parties.Count == 0)
        {
            return Error.Conflict(Texts.T("Цей документ ніхто не підписував і не погоджував, тому анулювати його за згодою сторін не можна."), PartiesUnavailableCode);
        }

        var possible = await desk.GetPossibleParticipantsAsync(parties, document.OrganizationUnitId, cancellationToken);
        var ids = parties.Where(static p => p.IsPerson).Select(static p => p.UserId).ToList();
        var departures = await db.Members.AsNoTracking()
            .Where(m => ids.Contains(m.Id) && m.LeftAt != null && !m.Positions.Any())
            .Select(static m => new { m.Id, m.LeftAt })
            .ToDictionaryAsync(static m => m.Id, static m => m.LeftAt!.Value, cancellationToken);
        var unavailable = parties
            .Where(p => p.IsPerson && !possible.Contains(p))
            .Select(static p => p.UserId)
            .Concat(document.Signers.Where(s => departures.TryGetValue(s.UserId, out var left) && s.DecidedAt <= left).Select(static s => s.UserId))
            .ToHashSet();
        if (unavailable.Count == 0)
        {
            return null;
        }

        var names = document.Signers.Where(s => unavailable.Contains(s.UserId)).OrderBy(static s => s.Order).Select(static s => s.User!.FullName);
        return Error.Conflict(
            Texts.T("Анулювати документ за згодою сторін зараз не можна: акт не зможуть підписати всі. Уже не працюють в організації або не мають потрібних прав: {0}.", string.Join(", ", names)),
            PartiesUnavailableCode);
    }

    /// <summary>
    /// Whether a document of this state may be annulled.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    private static Error? CheckState(Document document)
    {
        if (document.MayBeAnnulled)
        {
            return null;
        }

        if (document.IsAnnulmentAct)
        {
            return Error.Conflict(Texts.T("Акт про анулювання не можна анулювати."));
        }

        if (document.IsBeingAnnulled)
        {
            return Error.Conflict(Texts.T("Сторони вже розглядають акт про анулювання цього документа."), InProgressCode);
        }

        if (document.IsImported)
        {
            return Error.Conflict(Texts.T("Документ підписали поза кабінетом, тому анулювати його тут не можна: кабінет не може звернутися до його сторін."));
        }

        return document.Status switch
        {
            DocumentStatus.Annulled => Error.Conflict(Texts.T("Документ уже анульовано.")),
            DocumentStatus.Archived => Error.Conflict(Texts.T("Документ в архіві. Щоб анулювати його, спершу поверніть його з архіву.")),
            _ => Error.Conflict(Texts.T("Анулювати можна лише підписаний або погоджений документ.")),
        };
    }
}
