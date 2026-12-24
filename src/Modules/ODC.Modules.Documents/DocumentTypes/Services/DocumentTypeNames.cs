using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.DocumentTypes.Services;

/// <summary>
/// Shows the names of document types: those of the built-in ones are translated, those people gave are shown as they are.
/// Inside EF Core queries only in the final projection, and never for a value that is saved back.
/// </summary>
internal static class DocumentTypeNames
{
    /// <summary>
    /// The name in the language of the interface.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <param name="isBuiltIn">Whether the cabinet brought the type.</param>
    /// <returns>The name to show.</returns>
    public static string Display(string name, bool isBuiltIn) => isBuiltIn ? Translate(name) : name;

    /// <summary>
    /// The translation of a built-in name (each is written out, so the coverage test finds it).
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The name to show.</returns>
    private static string Translate(string name) => name switch
    {
        "Наказ" => Texts.In("document-kind", "Наказ"),
        "Розпорядження" => Texts.In("document-kind", "Розпорядження"),
        "Службова записка" => Texts.In("document-kind", "Службова записка"),
        "Заява" => Texts.In("document-kind", "Заява"),
        "Звіт" => Texts.In("document-kind", "Звіт"),
        "Протокол" => Texts.In("document-kind", "Протокол"),
        "Договір" => Texts.In("document-kind", "Договір"),
        "Довідка" => Texts.In("document-kind", "Довідка"),
        "Положення / інструкція" => Texts.In("document-kind", "Положення / інструкція"),
        "Лист" => Texts.In("document-kind", "Лист"),
        "Акт" => Texts.In("document-kind", "Акт"),
        "Інший документ" => Texts.In("document-kind", "Інший документ"),
        _ => name,
    };
}
