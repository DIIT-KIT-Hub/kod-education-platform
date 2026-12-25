using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Substitution.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// Decides whose step of a route a person may take now — their own first, else that of an absent colleague who named them
/// their substitute — and tells whoever else was asked once it is decided (scoped). A substitute acts under their own
/// name: only the place on the route is another's.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="visibility">Whether the user is a guest, who stands in for nobody.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class RouteActing(OrganizationDbContext db, DocumentVisibility visibility, TimeProvider timeProvider)
{
    /// <summary>
    /// Finds the step one document waits for this person to decide: a signature is made on each document by itself.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="role">The role of the step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step, or <see langword="null"/> when nothing is awaited of them in the role.</returns>
    public Task<ActingStep?> FindAsync(Document document, Guid userId, ParticipantRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return FindAsync([document], userId, role, cancellationToken);
    }

    /// <summary>
    /// Finds the step a document with its annexes waits for this person to decide, on any of them.
    /// </summary>
    /// <param name="package">The package with its routes.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="role">The role of the step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step, or <see langword="null"/> when the package waits for nothing of theirs in the role.</returns>
    public Task<ActingStep?> FindAsync(DocumentPackage package, Guid userId, ParticipantRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        return FindAsync(package.Documents, userId, role, cancellationToken);
    }

    /// <summary>
    /// Tells the substitutes of everybody a decision was awaited of that it is made: of the participant who came to it
    /// themselves, and of the other members of a group. The participants themselves are told by the documents. Nobody is told
    /// while a part of the package still waits for the same step.
    /// </summary>
    /// <param name="package">The package after the decision, before it is saved.</param>
    /// <param name="userId">Who decided.</param>
    /// <param name="step">The step they decided.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task TellSubstitutesAsync(DocumentPackage package, Guid userId, ActingStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(step);
        var stepUser = step.ActedFor ?? userId;
        if (!package.IsDecided(stepUser))
        {
            return;
        }

        var asked = package.Documents.SelectMany(d => d.AskedWith(stepUser)).Distinct().ToList();
        var substitutes = await ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow()))
            .Where(a => asked.Contains(a.MemberId) && a.SubstituteId != userId)
            .Select(static a => a.SubstituteId)
            .Distinct()
            .ToListAsync(cancellationToken);
        package.Main.AnnounceTaskDone(userId, [.. substitutes.Except(asked)]);
    }

    /// <summary>
    /// Finds the step some documents of one package wait for this person to decide.
    /// </summary>
    /// <param name="documents">The documents.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="role">The role of the step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step: their own first, else that of the absent colleague who comes first on the route.</returns>
    private async Task<ActingStep?> FindAsync(IReadOnlyList<Document> documents, Guid userId, ParticipantRole role, CancellationToken cancellationToken)
    {
        if (documents.Any(d => d.IsAwaiting(userId, role)))
        {
            return ActingStep.Own;
        }

        if (visibility.IsGuest)
        {
            return null;
        }

        var awaited = documents
            .SelectMany(d => d.Signers.Where(s => d.IsAwaiting(s.UserId, role)))
            .OrderBy(static s => s.Order)
            .Select(static s => s.UserId)
            .Distinct()
            .ToList();
        if (awaited.Count == 0)
        {
            return null;
        }

        var absences = await ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow()))
            .Where(a => a.SubstituteId == userId && awaited.Contains(a.MemberId))
            .Include(static a => a.Member)
            .Include(static a => a.Substitute)
            .ToListAsync(cancellationToken);
        return absences.MinBy(a => awaited.IndexOf(a.MemberId)) is { Member: { } absent, Substitute: { } substitute }
            ? new ActingStep(absent.Id, $"{substitute.ShortName} за: {absent.ShortName} (заміщення)")
            : null;
    }
}
