using Microsoft.Extensions.Options;
using ODC.Modules.Identity.Auth.Ldap.Options;
using ODC.Modules.Identity.Auth.Services;

namespace ODC.Modules.Identity.Auth.Ldap.Services;

/// <summary>
/// How many passwords the directories check at once: turns of their own, so a directory that hangs keeps nobody waiting who
/// signs in with the cabinet's password.
/// </summary>
/// <param name="options">The settings.</param>
internal sealed class LdapLane(IOptions<LdapOptions> options) : IDisposable
{
    /// <summary>
    /// Gets the turns.
    /// </summary>
    public PasswordLane Turns { get; } = new(options.Value.MaxConcurrentChecks, PasswordLane.ReservedOf(options.Value.MaxConcurrentChecks));

    /// <inheritdoc />
    public void Dispose() => Turns.Dispose();
}
