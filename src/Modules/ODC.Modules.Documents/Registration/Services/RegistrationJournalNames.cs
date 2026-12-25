using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Registration.Services;

/// <summary>
/// Shows the names of journals: those of the built-in ones are translated, those people gave are shown as they are. Inside
/// EF Core queries only in the final projection, and never for a value that is saved back.
/// </summary>
internal static class RegistrationJournalNames
{
    /// <summary>
    /// The name in the language of the interface.
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <param name="isBuiltIn">Whether the cabinet brought the journal.</param>
    /// <returns>The name to show.</returns>
    public static string Display(string name, bool isBuiltIn) => isBuiltIn ? Translate(name) : name;

    /// <summary>
    /// The translation of a built-in name (each is written out, so the coverage test finds it).
    /// </summary>
    /// <param name="name">The stored name.</param>
    /// <returns>The name to show.</returns>
    private static string Translate(string name) => name switch
    {
        "Вхідні документи" => Texts.T("Вхідні документи"),
        "Вихідні документи" => Texts.T("Вихідні документи"),
        "Внутрішні документи" => Texts.T("Внутрішні документи"),
        "Пропозиції громадян" => Texts.T("Пропозиції громадян"),
        "Заяви громадян" => Texts.T("Заяви громадян"),
        "Скарги громадян" => Texts.T("Скарги громадян"),
        "Запити на публічну інформацію" => Texts.T("Запити на публічну інформацію"),
        _ => name,
    };
}
