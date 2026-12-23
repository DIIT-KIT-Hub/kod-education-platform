using ODC.Modules.Documents.Signing.Commands.RelayMessage;
using ODC.Modules.Documents.Signing.Queries.GetTrustList;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Endpoints;

/// <summary>
/// What the signing library in the browser asks the server for: the trust list and the relay to the servers of the
/// providers. The trust list carries an entity tag, so browsers revalidate and download the 1.5 MB bundle again only after it
/// has changed.
/// </summary>
internal static class EuSignEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/eusign</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapEuSign(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/eusign")
            .WithTags("Signing")
            .ExcludeFromDescription()
            .MapEndpoint<GetProvidersEndpoint>()
            .MapEndpoint<GetCertificatesEndpoint>()
            .MapEndpoint<RelayMessageEndpoint>();
}
