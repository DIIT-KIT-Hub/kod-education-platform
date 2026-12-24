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
    /// Finds the step the document waits for this person to decide.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="role">The role of the step.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step, or <see langword="null"/> when nothing is awaited of them in the role.</returns>
    public async Task<ActingStep?> FindAsync(Document document, Guid userId, ParticipantRole role, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.IsAwaiting(userId, role))
        {
            return ActingStep.Own;
        }

        if (visibility.IsGuest)
        {
            return null;
        }

        var awaited = document.Signers.Where(s => document.IsAwaiting(s.UserId, role)).OrderBy(static s => s.Order).Select(static s => s.UserId).ToList();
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

    /// <summary>
    /// Tells the substitutes of everybody a decision was awaited of that it is made: of the participant who came to it
    /// themselves, and of the other members of a group. The participants themselves are told by the document.
    /// </summary>
    /// <param name="document">The document after the decision, before it is saved.</param>
    /// <param name="userId">Who decided.</param>
    /// <param name="step">The step they decided.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task TellSubstitutesAsync(Document document, Guid userId, ActingStep step, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(step);
        var stepUser = step.ActedFor ?? userId;
        var address = document.Signers.FirstOrDefault(s => s.UserId == stepUser)?.AddressId;
        var asked = document.Signers.Where(s => s.UserId == stepUser || (address is not null && s.AddressId == address)).Select(static s => s.UserId).ToList();
        var substitutes = await ActiveAbsences.On(db, DeadlineRules.DayOf(timeProvider.GetUtcNow()))
            .Where(a => asked.Contains(a.MemberId) && a.SubstituteId != userId)
            .Select(static a => a.SubstituteId)
            .Distinct()
            .ToListAsync(cancellationToken);
        document.AnnounceTaskDone(userId, [.. substitutes.Except(asked)]);
    }
}
