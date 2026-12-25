using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// A document brought in with signatures made elsewhere.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Gets where the document comes from.
    /// </summary>
    public DocumentOrigin Origin { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the document was signed elsewhere and brought in.
    /// </summary>
    public bool IsImported => Origin == DocumentOrigin.Imported;

    /// <summary>
    /// Gets a value indicating whether its links may change: an imported document is never edited, but it is tied to the
    /// documents it belongs with.
    /// </summary>
    public bool CanBeLinked => IsEditable || (IsImported && Status == DocumentStatus.Signed);

    /// <summary>
    /// Makes a new document one signed elsewhere: it counts as signed without a route, for good. Nobody of the cabinet
    /// becomes its signer, and it tells nobody that a route was completed.
    /// </summary>
    internal void AcceptAsImported()
    {
        if (Status != DocumentStatus.Draft || SubmittedAt is not null || IsComposed || _signers.Count > 0 || _addresses.Count > 0 || _signatures.Count > 0 || _annulled.Count > 0)
        {
            // A document of the cabinet never becomes signed past its route.
            throw new DomainException(Texts.T("Імпортованим може бути лише новий документ без маршруту."));
        }

        Origin = DocumentOrigin.Imported;
        Status = DocumentStatus.Signed;
    }
}
