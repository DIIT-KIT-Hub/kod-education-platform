namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// Which resolutions of a list are shown. For the assigned ones it is the state of the user's own part.
/// </summary>
public enum ResolutionListState
{
    /// <summary>A report is awaited.</summary>
    ToDo = 0,

    /// <summary>A report waits for the author.</summary>
    Reported = 1,

    /// <summary>A report is awaited and the last day has passed.</summary>
    Overdue = 2,

    /// <summary>A report is awaited and the last day is today or within three days.</summary>
    Soon = 3,

    /// <summary>The resolution is done.</summary>
    Done = 4,

    /// <summary>The resolution waits for its author's signature.</summary>
    Draft = 5,
}
