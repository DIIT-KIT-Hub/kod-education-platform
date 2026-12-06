using ODC.SharedKernel.Access;

namespace ODC.SharedKernel.Dtos;

/// <summary>
/// A permission as the API shows it: its code, module and the title and description in the reader's language.
/// </summary>
/// <param name="Code">The stable code (<c>documents.sign</c>).</param>
/// <param name="Module">The module it belongs to.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">What it allows.</param>
public sealed record PermissionDto(string Code, AppModule Module, string Title, string Description)
{
    /// <summary>
    /// Describes a permission of the catalog in the current culture.
    /// </summary>
    /// <param name="definition">The permission.</param>
    /// <returns>The description.</returns>
    public static PermissionDto From(PermissionDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new(definition.Code, definition.Module, definition.Title, definition.Description);
    }
}
