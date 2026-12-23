using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.DeleteSignedFile;
using ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;
using ODC.Modules.Documents.Signing.Commands.SaveSignedFile;
using ODC.Modules.Documents.Signing.Queries.DownloadSignedFile;
using ODC.Modules.Documents.Signing.Queries.DownloadTaxNumberEvidence;
using ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Modules.Documents.Signing.Queries.ListTaxNumberEvidence;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Documents.Signing.Endpoints;

/// <summary>
/// The signing tool: the files it keeps, and the proof that a taxpayer number is its signer's.
/// </summary>
internal static class SigningEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/signing</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSigning(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/signing")
            .WithTags("Signing")
            .MapEndpoint<ListSignedFilesEndpoint>()
            .MapEndpoint<GetSignedFileLimitsEndpoint>()
            .MapEndpoint<SaveSignedFileEndpoint>()
            .MapEndpoint<DownloadSignedFileSignatureEndpoint>()
            .MapEndpoint<DownloadSignedFileOriginalEndpoint>()
            .MapEndpoint<DeleteSignedFileEndpoint>()
            .MapEndpoint<IssueTaxNumberChallengeEndpoint>()
            .MapEndpoint<ConfirmTaxNumberEndpoint>()
            .MapEndpoint<ListTaxNumberEvidenceEndpoint>()
            .MapEndpoint<DownloadTaxNumberEvidenceEndpoint>();
}
