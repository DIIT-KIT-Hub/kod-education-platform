namespace ODC.Modules.Documents.Documents.History.Services;

/// <summary>
/// What the history reads of an audit entry.
/// </summary>
/// <param name="Action">The action.</param>
/// <param name="OccurredAt">When.</param>
/// <param name="UserId">Who acted.</param>
/// <param name="Changes">The record of the changes (of <see cref="HistoryTimeline.WithChanges"/> only); it never leaves the server.</param>
internal sealed record HistoryEntry(string Action, DateTimeOffset OccurredAt, Guid? UserId, string? Changes);
