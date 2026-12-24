namespace ODC.Modules.Documents.Documents.Deadlines.Domain;

/// <summary>
/// What a participant was reminded of.
/// </summary>
public enum DeadlineNoticeKind
{
    /// <summary>The deadline comes in some days.</summary>
    Ahead = 0,

    /// <summary>The deadline is today.</summary>
    DueDay = 1,

    /// <summary>The deadline has passed.</summary>
    Overdue = 2,
}
