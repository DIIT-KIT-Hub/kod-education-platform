using ODC.Modules.Documents.Documents.External.Commands.AddExternalSignature;
using ODC.Modules.Documents.Documents.External.Commands.EnterInvitationCode;
using ODC.Modules.Documents.Documents.External.Commands.ExternalSigningTurn;
using ODC.Modules.Documents.Documents.External.Commands.IdentifyExternalSigner;
using ODC.Modules.Documents.Documents.External.Commands.IssueExternalChallenge;
using ODC.Modules.Documents.Documents.External.Commands.LeaveExternalSession;
using ODC.Modules.Documents.Documents.External.Commands.RefuseExternalDocument;
using ODC.Modules.Documents.Documents.External.Commands.ResendInvitation;
using ODC.Modules.Documents.Documents.External.Commands.RevokeInvitation;
using ODC.Modules.Documents.Documents.External.Queries.DownloadExternalFile;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalDocument;
using ODC.Modules.Documents.Documents.External.Queries.GetExternalSession;
using ODC.Modules.Documents.Documents.External.Queries.GetSigningPageInfo;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Signing.Commands.RelayMessage;
using ODC.Modules.Documents.Signing.Queries.GetTrustList;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Documents.External.Endpoints;

/// <summary>
/// The addresses of the signing without an account (<see cref="ExternalSurface"/> names every one an invited person reaches)
/// and the author's actions with the invitations.
/// </summary>
internal static class ExternalSigningEndpoints
{
    /// <summary>
    /// The beginning of the public addresses.
    /// </summary>
    private const string Root = $"{ApiRoutes.Root}/external-signing";

    /// <summary>
    /// The name of the group in the description of the API.
    /// </summary>
    private const string Tag = "External signing";

    /// <summary>
    /// Maps <c>/api/v1/external-signing</c> and <c>/api/v1/documents/{id}/external-invitations</c>.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapExternalSigning(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup(Root).WithTags(Tag).MapEndpoint<GetSigningPageInfoEndpoint>();

        // Before a code is entered there is nobody to ask who they are.
        endpoints.MapGroup(Root).WithTags(Tag).AllowAnonymous().WithMetadata(new ExternalSignerAttribute())
            .MapEndpoint<GetExternalSessionEndpoint>()
            .MapEndpoint<EnterInvitationCodeEndpoint>()
            .MapEndpoint<LeaveExternalSessionEndpoint>();

        // The holder of a code: the key is read and shown with these, and nothing of the document is told.
        Invited(endpoints, Root, proven: false)
            .MapEndpoint<IssueExternalChallengeEndpoint>()
            .MapEndpoint<IdentifyExternalSignerEndpoint>();
        Invited(endpoints, $"{Root}/eusign", proven: false)
            .MapEndpoint<RelayMessageEndpoint>()
            .MapEndpoint<GetProvidersEndpoint>()
            .MapEndpoint<GetCertificatesEndpoint>();

        // The person the author invited, whose key said so.
        Invited(endpoints, $"{Root}/document", proven: true)
            .MapEndpoint<GetExternalDocumentEndpoint>()
            .MapEndpoint<DownloadExternalFileEndpoint>()
            .MapEndpoint<ExternalSigningTurnEndpoint>()
            .MapEndpoint<AddExternalSignatureEndpoint>()
            .MapEndpoint<RefuseExternalDocumentEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/documents")
            .WithTags("Documents")
            .RequirePermission(Permissions.Documents.View)
            .MapEndpoint<ResendInvitationEndpoint>()
            .MapEndpoint<RevokeInvitationEndpoint>();
    }

    /// <summary>
    /// A group only the cookie of an invitation in force opens.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    /// <param name="prefix">The beginning of its addresses.</param>
    /// <param name="proven">Whether the person must have proved who they are.</param>
    /// <returns>The group.</returns>
    private static RouteGroupBuilder Invited(IEndpointRouteBuilder endpoints, string prefix, bool proven)
        => endpoints.MapGroup(prefix).WithTags(Tag).WithMetadata(new ExternalSignerAttribute()).AddEndpointFilter(new ExternalCaseFilter(proven));
}
