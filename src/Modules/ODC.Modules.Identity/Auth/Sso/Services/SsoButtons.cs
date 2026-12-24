using ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;

namespace ODC.Modules.Identity.Auth.Sso.Services;

/// <summary>
/// Remembers the providers of the sign-in page for a minute, per server: everybody who opens it asks for them. A change on
/// this server is seen at once.
/// </summary>
/// <param name="time">The clock.</param>
internal sealed class SsoButtons(TimeProvider time)
{
    /// <summary>
    /// How long the list is remembered.
    /// </summary>
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(1);

    /// <summary>
    /// The list and when it was read.
    /// </summary>
    private volatile Snapshot? _current;

    /// <summary>
    /// The remembered list.
    /// </summary>
    /// <returns>The providers, or <see langword="null"/> when they must be read.</returns>
    public IReadOnlyList<SsoProviderDto>? Find() => _current is { } current && time.GetUtcNow() - current.ReadAt < Lifetime ? current.Providers : null;

    /// <summary>
    /// Remembers the list.
    /// </summary>
    /// <param name="providers">The providers.</param>
    public void Keep(IReadOnlyList<SsoProviderDto> providers) => _current = new Snapshot(providers, time.GetUtcNow());

    /// <summary>
    /// Forgets the list after a change.
    /// </summary>
    public void Forget() => _current = null;

    /// <summary>
    /// A list at a moment.
    /// </summary>
    /// <param name="Providers">The providers.</param>
    /// <param name="ReadAt">The moment.</param>
    private sealed record Snapshot(IReadOnlyList<SsoProviderDto> Providers, DateTimeOffset ReadAt);
}
