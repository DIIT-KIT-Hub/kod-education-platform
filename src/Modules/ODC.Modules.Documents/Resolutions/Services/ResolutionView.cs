using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Resolutions.Domain;

namespace ODC.Modules.Documents.Resolutions.Services;

/// <summary>
/// The resolutions of a document as one person sees them, and what they may do with each.
/// </summary>
/// <param name="Document">The document.</param>
/// <param name="Tree">All its resolutions.</param>
/// <param name="Readable">Those the person reads.</param>
/// <param name="UserId">The person.</param>
/// <param name="Absent">The colleagues they stand in for today.</param>
/// <param name="Manages">Whether they manage the document (<c>documents.manage</c> where it belongs).</param>
/// <param name="Moment">The current moment.</param>
internal sealed record ResolutionView(
    Document Document,
    ResolutionTree Tree,
    IReadOnlySet<Guid> Readable,
    Guid UserId,
    IReadOnlySet<Guid> Absent,
    bool Manages,
    DateTimeOffset Moment)
{
    /// <summary>
    /// Whether the person reports about a part: their own, or that of a colleague they stand in for.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <param name="assignee">The part.</param>
    /// <returns>Whether they do.</returns>
    public bool MayReport(Resolution resolution, ResolutionAssignee assignee)
        => resolution.State == ResolutionState.Active && assignee.IsAwaited && (assignee.UserId == UserId || Absent.Contains(assignee.UserId));

    /// <summary>
    /// Whether the person hands a part of the resolution on: the responsible person themselves, never their substitute.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <returns>Whether they do.</returns>
    public bool MayDelegate(Resolution resolution)
        => resolution.State == ResolutionState.Active && resolution.Depth < Resolution.MaxDepth && resolution.Responsible.UserId == UserId;

    /// <summary>
    /// Whether the person accepts and returns the reports: who wrote the resolution.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <returns>Whether they do.</returns>
    public bool MayDecide(Resolution resolution) => resolution.State == ResolutionState.Active && resolution.AuthorId == UserId;

    /// <summary>
    /// Whether the person cancels the resolution, moves its last day, changes its people and its control: who wrote it or one
    /// above it, and whoever manages the document.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <returns>Whether they do.</returns>
    public bool MayChange(Resolution resolution)
        => resolution.IsOpen && (Manages || Tree.IsWrittenBy(resolution, UserId));

    /// <summary>
    /// Whether the person signs the resolution as it is now: its author, while the document takes resolutions and this
    /// wording is not signed yet.
    /// </summary>
    /// <param name="resolution">The resolution.</param>
    /// <returns>Whether they do.</returns>
    public bool MaySign(Resolution resolution)
        => resolution.IsOpen && resolution.AuthorId == UserId && resolution.SignedWording != resolution.Wording && ResolutionDesk.TakesResolutions(Document);
}
