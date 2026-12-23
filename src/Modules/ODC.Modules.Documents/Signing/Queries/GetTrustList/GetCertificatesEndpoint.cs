using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Queries.GetTrustList;

/// <summary>
/// <c>GET /api/v1/eusign/certificates</c>.
/// </summary>
internal sealed class GetCertificatesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("certificates", Handle).WithLongAnswer();

    /// <summary>
    /// Gets the certificates of the authorities (<c>CACertificates.p7b</c>).
    /// </summary>
    /// <param name="trustList">The current trust list.</param>
    /// <param name="response">The response.</param>
    /// <returns>The bundle, or 304.</returns>
    private static FileContentHttpResult Handle(TrustListStore trustList, HttpResponse response)
    {
        var list = trustList.Current;
        return TrustListAnswer.Of(response, list.Certificates, "application/x-pkcs7-certificates", list.CertificatesETag, list.UpdatedAt);
    }
}
