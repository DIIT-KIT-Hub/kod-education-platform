using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Domain;

namespace ODC.Modules.Documents.Documents.External.Services;

/// <summary>
/// An invitation in force with what it is about.
/// </summary>
/// <param name="Invitation">The invitation.</param>
/// <param name="Package">The document (never one with annexes).</param>
/// <param name="Signer">The person's place on the route.</param>
internal sealed record ExternalCase(ExternalInvitation Invitation, DocumentPackage Package, InvitedSigner Signer)
{
    /// <summary>
    /// Gets the document.
    /// </summary>
    public Document Document => Package.Main;
}
