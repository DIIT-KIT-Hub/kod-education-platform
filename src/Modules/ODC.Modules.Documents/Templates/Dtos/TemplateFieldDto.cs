using ODC.Modules.Documents.Templates.Domain;

namespace ODC.Modules.Documents.Templates.Dtos;

/// <summary>
/// A place a template may hold.
/// </summary>
/// <param name="Key">The key, written as <c>{{key}}</c>.</param>
/// <param name="Label">What is put there.</param>
public sealed record TemplateFieldDto(string Key, string Label)
{
    /// <summary>
    /// Makes the contract of a place.
    /// </summary>
    /// <param name="field">The place.</param>
    /// <returns>The contract.</returns>
    public static TemplateFieldDto Of(TemplateField field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return new TemplateFieldDto(field.Key, field.Label);
    }
}
