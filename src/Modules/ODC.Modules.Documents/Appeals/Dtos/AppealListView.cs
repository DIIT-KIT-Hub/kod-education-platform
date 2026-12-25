namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// The tabs of the list of appeals.
/// </summary>
public enum AppealListView
{
    /// <summary>Those that are not closed.</summary>
    InWork,

    /// <summary>Those whose deadline passed without an answer.</summary>
    Overdue,

    /// <summary>Those that are not closed and are watched.</summary>
    Controlled,

    /// <summary>Every one.</summary>
    All,
}
