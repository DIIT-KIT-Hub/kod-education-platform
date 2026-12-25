using System.Collections.Frozen;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// The permissions an API key may be given: the documents and the structure a route is made of. Nothing that gives powers to
/// people (accounts, roles, the platform), nothing personal (chats, requests, the audit trail) and no signing, which is made
/// in a browser with the person's own key, is ever on this list. <see cref="Mcp"/> is the one scope that is no permission: it
/// opens one more way of reading what the others allow.
/// </summary>
internal static class ApiKeyScopes
{
    /// <summary>
    /// The scope of the MCP address (AI assistants): it gives no data by itself, each tool asks for the scope of what it reads.
    /// </summary>
    public const string Mcp = "mcp.read";

    /// <summary>
    /// Gets the scopes in the order the page shows them.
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
        Mcp,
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
        Permissions.Documents.Manage,
        Mcp);

    /// <summary>
    /// Whether the owner may give a scope to a key: they have the permission, and for <see cref="Mcp"/> the one to see documents.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="has">Whether the owner has a permission.</param>
    /// <returns>The result.</returns>
    public static bool IsHeld(string scope, Func<string, bool> has) => has(scope == Mcp ? Permissions.Documents.View : scope);

    /// <summary>
    /// Whether a set of scopes may be given to a key.
    /// </summary>
    /// <param name="scopes">The chosen scopes.</param>
    /// <param name="holds">Whether the owner has a permission.</param>
    /// <returns>The result.</returns>
    public static bool AreAllowed(IReadOnlyCollection<string> scopes, Func<string, bool> holds)
        => scopes.Count > 0
            && scopes.All(scope => All.Contains(scope, StringComparer.Ordinal) && IsHeld(scope, holds))
            && (!scopes.Any(NeedView.Contains) || scopes.Contains(Permissions.Documents.View, StringComparer.Ordinal));

    /// <summary>
    /// Names a scope for the page.
    /// </summary>
    /// <param name="code">The code of the scope.</param>
    /// <returns>The scope.</returns>
    public static ApiKeyScopeDto Describe(string code)
    {
        if (code == Mcp)
        {
            return new ApiKeyScopeDto(
                code,
                Texts.T("Читання через MCP (для ШІ-асистентів)"),
                Texts.T("ШІ-асистент зможе читати документи в межах інших дозволів ключа, але нічого не змінить і не підпише. Прочитане потрапляє до постачальника асистента."));
        }

        var permission = Permissions.All.FirstOrDefault(p => p.Code == code);
        return new ApiKeyScopeDto(code, permission?.Title ?? code, permission?.Description ?? string.Empty);
    }
}
