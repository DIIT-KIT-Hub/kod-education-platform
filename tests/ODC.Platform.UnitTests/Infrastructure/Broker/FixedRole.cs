using ODC.Platform.Modules;

namespace ODC.Platform.UnitTests.Infrastructure.Broker;

/// <summary>
/// The role of a process of the tests.
/// </summary>
/// <param name="role">The role.</param>
internal sealed class FixedRole(ProcessRole role) : IProcessRole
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
