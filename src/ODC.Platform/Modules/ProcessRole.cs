namespace ODC.Platform.Modules;

/// <summary>
/// The part of the cabinet a process does (<c>Hosting:Role</c>). Every role is the same executable with the same settings.
/// </summary>
public enum ProcessRole
{
    /// <summary>
    /// Everything in one process: the site and the background work.
    /// </summary>
    All,

    /// <summary>
    /// The site: the API, the live connections, the sign-in and the client's page.
    /// </summary>
    Web,

    /// <summary>
    /// The background work; it answers nothing but its health.
    /// </summary>
    Worker,
}
