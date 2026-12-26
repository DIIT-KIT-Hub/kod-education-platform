namespace ODC.Platform.Modules;

/// <summary>
/// The role the settings gave this process.
/// </summary>
/// <param name="role">The role.</param>
internal sealed class CurrentProcessRole(ProcessRole role) : IProcessRole
{
    /// <inheritdoc />
    public ProcessRole Role => role;

    /// <inheritdoc />
    public bool ServesRequests => role is ProcessRole.All or ProcessRole.Web;

    /// <inheritdoc />
    public bool IssuesTokens => role is ProcessRole.All or ProcessRole.Auth;

    /// <inheritdoc />
    public bool AnswersRequests => ServesRequests || IssuesTokens;

    /// <inheritdoc />
    public bool RunsBackgroundWork => role is ProcessRole.All or ProcessRole.Worker;
}
