using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A person without an account on the route, as the author typed them.
/// </summary>
/// <param name="Id">Their place on the route (among the people whose signatures are kept).</param>
/// <param name="Name">What the author calls them.</param>
/// <param name="Email">The address of the invitation.</param>
/// <param name="TaxNumber">The taxpayer number their certificate must carry, if one is named.</param>
/// <param name="Edrpou">The organization's code their certificate must carry, if one is named.</param>
/// <param name="EuropeanIdentifier">The identifier a certificate issued in the EU must carry, when the person signs with such a key in a program of their own.</param>
public sealed record InviteeEditDto(Guid Id, string Name, string Email, string? TaxNumber, string? Edrpou, string? EuropeanIdentifier)
{
    /// <summary>
    /// Describes a place on a route.
    /// </summary>
    /// <param name="signer">The place.</param>
    /// <returns>The person.</returns>
    internal static InviteeEditDto Of(InvitedSigner signer) => new(signer.Id, signer.Name, signer.Email, signer.TaxNumber, signer.Edrpou, signer.EuropeanIdentifier);
}
