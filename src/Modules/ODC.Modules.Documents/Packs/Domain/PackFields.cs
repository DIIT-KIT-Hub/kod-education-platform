using ODC.Modules.Documents.DocumentTypes.Domain;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// Short forms of the own fields the packs define.
/// </summary>
internal static class PackFields
{
    /// <summary>
    /// A line of text.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <param name="isRequired">Whether the author has to fill it in.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Text(string key, string label, bool isRequired = false) => new(key, label, DocumentFieldKind.Text, isRequired, null, []);

    /// <summary>
    /// Several lines of text.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Multiline(string key, string label) => new(key, label, DocumentFieldKind.Multiline, false, null, []);

    /// <summary>
    /// A number.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Number(string key, string label) => new(key, label, DocumentFieldKind.Number, false, null, []);

    /// <summary>
    /// A day.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <param name="isRequired">Whether the author has to fill it in.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Date(string key, string label, bool isRequired = false) => new(key, label, DocumentFieldKind.Date, isRequired, null, []);

    /// <summary>
    /// A yes or no.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Flag(string key, string label) => new(key, label, DocumentFieldKind.Flag, false, null, []);

    /// <summary>
    /// One of the given options.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="label">The label in Ukrainian.</param>
    /// <param name="options">The options.</param>
    /// <returns>The field.</returns>
    public static DocumentFieldDefinition Choice(string key, string label, params string[] options) => new(key, label, DocumentFieldKind.Choice, false, null, options);
}
