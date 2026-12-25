namespace ODC.Platform.Modules;

/// <summary>
/// What this process does, decided once at its start.
/// </summary>
public interface IProcessRole
{
    /// <summary>
    /// Gets the role.
    /// </summary>
    ProcessRole Role { get; }

    /// <summary>
    /// Gets a value indicating whether the process answers people's requests.
    /// </summary>
    bool ServesRequests { get; }

    /// <summary>
    /// Gets a value indicating whether the process does the cabinet's background work.
    /// </summary>
    bool RunsBackgroundWork { get; }
}
