using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Services;

/// <summary>
/// The names of the states of documents and participants in the language of the interface, for the files the cabinet makes.
/// </summary>
internal static class DocumentNames
{
    /// <summary>
    /// The name of a state of a document.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The name.</returns>
    public static string Of(DocumentStatus status) => status switch
    {
        DocumentStatus.Draft => Texts.In("document-status", "Чернетка"),
        DocumentStatus.InSigning => Texts.In("document-status", "На розгляді"),
        DocumentStatus.Signed => Texts.In("document-status", "Підписано"),
        DocumentStatus.Approved => Texts.In("document-status", "Погоджено"),
        DocumentStatus.Rejected => Texts.In("document-status", "Відхилено"),
        DocumentStatus.Annulled => Texts.In("document-status", "Анульовано"),
        _ => Texts.In("document-status", "В архіві"),
    };

    /// <summary>
    /// The name of what a participant decided, as it stands after a name.
    /// </summary>
    /// <param name="status">The decision.</param>
    /// <returns>The name.</returns>
    public static string Of(SignerStatus status) => status switch
    {
        SignerStatus.Signed => Texts.In("signer-status", "підписано"),
        SignerStatus.Approved => Texts.In("signer-status", "погоджено"),
        SignerStatus.Acknowledged => Texts.In("signer-status", "ознайомлено"),
        SignerStatus.Informed => Texts.In("signer-status", "копію надіслано"),
        SignerStatus.Rejected => Texts.In("signer-status", "відмова"),
        SignerStatus.Superseded => Texts.In("signer-status", "виконано іншим учасником"),
        _ => Texts.In("signer-status", "очікується"),
    };
}
