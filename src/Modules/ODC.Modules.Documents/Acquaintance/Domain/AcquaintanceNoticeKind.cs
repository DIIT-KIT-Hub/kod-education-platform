namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// What a reminder of a round says.
/// </summary>
public enum AcquaintanceNoticeKind
{
    /// <summary>The due day comes in some days.</summary>
    Ahead = 0,

    /// <summary>The due day is today.</summary>
    DueDay = 1,

    /// <summary>The due day has passed.</summary>
    Overdue = 2,

    /// <summary>Whoever keeps the round asked to remind.</summary>
    Requested = 3,
}
