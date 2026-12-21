using ODC.Platform.Infrastructure.Tenancy.Authorization;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The permissions of accounts: those a test names for people who work in an organization outside the tests' database,
/// else those of the database.
/// </summary>
/// <param name="resolved">The permissions in the tests' database.</param>
/// <param name="elsewhere">The permissions of people who work elsewhere, by account.</param>
internal sealed class ScriptedPermissions(IAccountPermissions resolved, IReadOnlyDictionary<Guid, IReadOnlySet<string>> elsewhere) : IAccountPermissions
{
    /// <inheritdoc />
    public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
        => elsewhere.TryGetValue(userId, out var permissions) ? Task.FromResult(permissions) : resolved.GetUnionAsync(userId, cancellationToken);
}
