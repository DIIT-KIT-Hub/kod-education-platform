using System.Collections.Frozen;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The permissions an API key may be given: the documents and the structure a route is made of. Nothing that gives powers to
/// people (accounts, roles, the platform), nothing personal (chats, requests, the audit trail) and no signing, which is made
/// in a browser with the person's own key, is ever on this list.
/// </summary>
internal static class ApiKeyScopes
{
    /// <summary>
    /// Gets the permissions in the order the page shows them.
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        Permissions.Documents.View,
        Permissions.Documents.ViewUnit,
        Permissions.Documents.ViewOrganization,
        Permissions.Documents.ViewAll,
        Permissions.Documents.Create,
        Permissions.Documents.Manage,
        Permissions.Structure.View,
    ];

    /// <summary>
    /// Gets the scopes that work only together with <see cref="Permissions.Documents.View"/>: every address of the documents
    /// asks for it first.
    /// </summary>
    private static FrozenSet<string> NeedView { get; } = FrozenSet.Create(
        StringComparer.Ordinal,
        Permissions.Documents.ViewUnit,
        Permissions.Documents.ViewOrganization,
        Permissions.Documents.ViewAll,
        Permissions.Documents.Create,
        Permissions.Documents.Manage);

    /// <summary>
    /// Whether a set of scopes may be given to a key.
    /// </summary>
    /// <param name="scopes">The chosen scopes.</param>
    /// <param name="holds">Whether the owner has a permission.</param>
    /// <returns>The result.</returns>
    public static bool AreAllowed(IReadOnlyCollection<string> scopes, Func<string, bool> holds)
        => scopes.Count > 0
            && scopes.All(scope => All.Contains(scope, StringComparer.Ordinal) && holds(scope))
            && (!scopes.Any(NeedView.Contains) || scopes.Contains(Permissions.Documents.View, StringComparer.Ordinal));

    /// <summary>
    /// Names a scope for the page.
    /// </summary>
    /// <param name="code">The permission.</param>
    /// <returns>The scope.</returns>
    public static ApiKeyScopeDto Describe(string code)
    {
        var permission = Permissions.All.FirstOrDefault(p => p.Code == code);
        return new ApiKeyScopeDto(code, permission?.Title ?? code, permission?.Description ?? string.Empty);
    }
}
