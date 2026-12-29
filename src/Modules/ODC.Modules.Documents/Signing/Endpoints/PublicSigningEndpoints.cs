using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Commands.RelayVisitorMessage;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Queries.GetTrustList;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Endpoints;

/// <summary>
/// What the signing library asks the server for on the page where anybody signs a file of their own without an account: the
/// trust list and the relay to the providers. No address here takes a file, a key or a signature.
/// </summary>
internal static class PublicSigningEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/public-signing/eusign</c>. Nobody is asked who they are, so a signed-in person signs through
    /// <c>/api/v1/eusign</c>; while the page is off, every address answers 404.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapPublicSigning(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/public-signing/eusign")
            .WithTags("Signing")
            .ExcludeFromDescription()
            .AllowAnonymous()
            .WithMetadata(new WithoutSignInAttribute())
            .AddEndpointFilter(static async (context, next) =>
                context.HttpContext.RequestServices.GetRequiredService<IOptions<SigningOptions>>().Value.PublicTool.Enabled
                    ? await next(context)
                    : Error.NotFound().ToProblem())
            .MapEndpoint<GetProvidersEndpoint>()
            .MapEndpoint<GetCertificatesEndpoint>()
            .MapEndpoint<RelayVisitorMessageEndpoint>();
}
