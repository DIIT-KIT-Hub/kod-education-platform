namespace ODC.Platform.Modules;

/// <summary>
/// In which processes of the cabinet a background service runs (<see cref="BackgroundWork"/>). A process with the role
/// <see cref="ProcessRole.All"/> runs the services of every place.
/// </summary>
public enum WorkPlace
{
    /// <summary>
    /// In the worker: the work belongs to the cabinet, and the databases hold all it needs to know.
    /// </summary>
    Worker,

    /// <summary>
    /// In the process that answers the requests: the service keeps something those need in its memory.
    /// </summary>
    Web,

    /// <summary>
    /// In each process: the service finishes what this very process remembers.
    /// </summary>
    Every,
}
