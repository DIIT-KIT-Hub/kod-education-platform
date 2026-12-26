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
    /// The site: the API, the live connections and the client's page. It only checks the access tokens: signing people in
    /// and renewing their tokens is the authentication server's.
    /// </summary>
    Web,

    /// <summary>
    /// The background work; it answers nothing but its health.
    /// </summary>
    Worker,

    /// <summary>
    /// The authentication server: the sign-in, the activation, the profile and the sign-in providers. It alone holds the key
    /// that signs the tokens, and it serves nothing else of the cabinet.
    /// </summary>
    Auth,
}
