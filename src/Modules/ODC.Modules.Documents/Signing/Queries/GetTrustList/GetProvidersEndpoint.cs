using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Queries.GetTrustList;

/// <summary>
/// <c>GET /api/v1/eusign/providers</c>.
/// </summary>
internal sealed class GetProvidersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("providers", Handle).WithLongAnswer();

    /// <summary>
    /// Gets the providers (<c>CAs.json</c>).
    /// </summary>
    /// <param name="trustList">The current trust list.</param>
    /// <param name="response">The response.</param>
    /// <returns>The list, or 304.</returns>
    private static FileContentHttpResult Handle(TrustListStore trustList, HttpResponse response)
    {
        var list = trustList.Current;
        return TrustListAnswer.Of(response, list.Providers, MediaTypeNames.Application.Json, list.ProvidersETag, list.UpdatedAt);
    }
}
