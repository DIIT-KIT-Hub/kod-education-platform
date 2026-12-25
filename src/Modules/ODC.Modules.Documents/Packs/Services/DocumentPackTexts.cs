using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Packs.Services;

/// <summary>
/// Shows the texts of the packs in the language of the interface. What an installation stores stays Ukrainian, like
/// everything the cabinet seeds.
/// </summary>
internal static class DocumentPackTexts
{
    /// <summary>
    /// The context of the translations: a name of a pack may be translated otherwise than the same word elsewhere.
    /// </summary>
    public const string Context = "document-pack";

    /// <summary>
    /// Translates a text of a pack. <c>DocumentPackDefinitionTests</c> holds every one of them to a translation.
    /// </summary>
    /// <param name="text">The Ukrainian text.</param>
    /// <returns>The text to show.</returns>
    public static string Display(string text) => Texts.In(Context, text);
}
