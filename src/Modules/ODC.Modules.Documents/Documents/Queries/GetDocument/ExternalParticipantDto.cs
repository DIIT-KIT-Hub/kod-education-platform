using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.External.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// What a participant without an account has beside the name: how they are recognized and where their invitation stands.
/// Everybody who sees the document sees that they are invited and the state; the address and the numbers only its author.
/// </summary>
/// <param name="Email">The address of the invitation, for the author.</param>
/// <param name="TaxNumber">The taxpayer number their key must carry, for the author.</param>
/// <param name="Edrpou">The organization's code their key must carry, for the author.</param>
/// <param name="Invitation">The invitation of the present sending, or <see langword="null"/> when there is none (yet).</param>
/// <param name="IsEuropean">Whether they sign in a program of their own, with a certificate issued in the EU.</param>
/// <param name="EuropeanIdentifier">The identifier their certificate must carry, for the author.</param>
public sealed record ExternalParticipantDto(string? Email, string? TaxNumber, string? Edrpou, ExternalInvitationDto? Invitation, bool IsEuropean, string? EuropeanIdentifier)
{
    /// <summary>
    /// Describes a place on a route.
    /// </summary>
    /// <param name="signer">The place.</param>
    /// <param name="invitation">Where the invitation stands.</param>
    /// <param name="isAuthor">Whether the reader is the document's author.</param>
    /// <returns>The description.</returns>
    internal static ExternalParticipantDto Of(InvitedSigner signer, ExternalInvitationDto? invitation, bool isAuthor)
        => isAuthor
            ? new(signer.Email, signer.TaxNumber, signer.Edrpou, invitation, signer.IsEuropean, signer.EuropeanIdentifier)
            : new(null, null, null, invitation, signer.IsEuropean, null);
}
