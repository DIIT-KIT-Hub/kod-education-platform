using ODC.Modules.Documents.Documents.Verification.Commands.CreateVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Commands.RevokeVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationCode;
using ODC.Modules.Documents.Documents.Verification.Queries.GetVerificationQrCode;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.Verification.Endpoints;

/// <summary>
/// The verification protocol and the public code of a document, and the public address that reads it.
/// </summary>
internal static class DocumentVerificationEndpoints
{
    /// <summary>
    /// Maps the addresses under <c>/api/v1/documents/{id}</c> and <c>/api/v1/verification</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapDocumentVerification(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<GetDocumentVerificationEndpoint>()
            .MapEndpoint<GetVerificationCodeEndpoint>()
            .MapEndpoint<CreateVerificationCodeEndpoint>()
            .MapEndpoint<RevokeVerificationCodeEndpoint>()
            .MapEndpoint<GetVerificationQrCodeEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/verification")
            .WithTags("Documents")
            .MapEndpoint<VerifyDocumentEndpoint>();
    }
}
