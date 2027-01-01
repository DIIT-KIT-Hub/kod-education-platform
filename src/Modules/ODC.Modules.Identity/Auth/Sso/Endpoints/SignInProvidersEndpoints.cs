using ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;
using ODC.Modules.Identity.Auth.Saml.Queries.ReadSamlMetadata;
using ODC.Modules.Identity.Auth.Sso.Commands.CreateSignInProvider;
using ODC.Modules.Identity.Auth.Sso.Commands.DeleteSignInProvider;
using ODC.Modules.Identity.Auth.Sso.Commands.UpdateSignInProvider;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Identity.Auth.Sso.Endpoints;

/// <summary>
/// The administration of the sign-in providers: the platform's, since a provider vouches for people of every organization.
/// </summary>
internal static class SignInProvidersEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/sign-in-providers</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSignInProviders(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/sign-in-providers")
            .WithTags("SignInProviders")
            .RequirePermission(Permissions.Administration.AllOrganizations)
            .MapEndpoint<ListSignInProvidersEndpoint>()
            .MapEndpoint<CreateSignInProviderEndpoint>()
            .MapEndpoint<UpdateSignInProviderEndpoint>()
            .MapEndpoint<DeleteSignInProviderEndpoint>()
            .MapEndpoint<CheckSignInDirectoryEndpoint>()
            .MapEndpoint<ReadSamlMetadataEndpoint>();
}
