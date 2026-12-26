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
    /// Gets a value indicating whether the process serves the cabinet's API, the live connections and the client's page.
    /// </summary>
    bool ServesRequests { get; }

    /// <summary>
    /// Gets a value indicating whether the process signs people in: it holds the signing key and issues and renews the tokens.
    /// </summary>
    bool IssuesTokens { get; }

    /// <summary>
    /// Gets a value indicating whether the process answers people's requests at all, those of the cabinet or of the sign-in.
    /// </summary>
    bool AnswersRequests { get; }

    /// <summary>
    /// Gets a value indicating whether the process does the cabinet's background work.
    /// </summary>
    bool RunsBackgroundWork { get; }
}
