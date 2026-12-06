using ODC.Platform.Shared.Domain.Access;

namespace ODC.Modules.People.PermissionCatalog.Queries.ListPermissions;

/// <summary>
/// A standard role as the API shows it, a template for the role editor.
/// </summary>
/// <param name="Code">The stable code.</param>
/// <param name="Name">The name in the reader's language.</param>
/// <param name="Description">The description in the reader's language.</param>
/// <param name="Permissions">The codes of its permissions.</param>
/// <param name="IsLeadership">Whether it is a leadership role.</param>
public sealed record SystemRoleDto(string Code, string Name, string Description, IReadOnlyList<string> Permissions, bool IsLeadership)
{
    /// <summary>
    /// Describes a standard role in the current culture.
    /// </summary>
    /// <param name="definition">The role.</param>
    /// <returns>The description.</returns>
    public static SystemRoleDto From(SystemRoleDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new(definition.Code, definition.Name, definition.Description, definition.Permissions, definition.IsLeadership);
    }
}
