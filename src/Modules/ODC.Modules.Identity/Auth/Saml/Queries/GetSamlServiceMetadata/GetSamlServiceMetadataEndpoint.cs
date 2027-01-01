using System.Text;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;

namespace ODC.Modules.Identity.Auth.Saml.Queries.GetSamlServiceMetadata;

/// <summary>
/// <c>GET /api/v1/auth/sso/saml/metadata</c>.
/// </summary>
internal sealed class GetSamlServiceMetadataEndpoint : IEndpoint
{
    /// <summary>
    /// The media type of the metadata (SAML 2.0 Metadata, appendix A).
    /// </summary>
    private const string MediaType = "application/samlmetadata+xml";

    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("saml/metadata", HandleAsync)
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute());

    /// <summary>
    /// Gives the cabinet's metadata of SAML 2.0 to a provider: its entity ID and the address of the answers.
    /// </summary>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The XML.</returns>
    private static async Task<ContentHttpResult> HandleAsync(IRequestHandler<GetSamlServiceMetadataQuery, string> handler, CancellationToken cancellationToken)
        => TypedResults.Text(await handler.HandleAsync(new GetSamlServiceMetadataQuery(), cancellationToken), MediaType, Encoding.UTF8);
}
