using ODC.Modules.Identity.Auth.Saml.Commands.CompleteSaml;
using ODC.Modules.Identity.Auth.Saml.Queries.GetSamlServiceMetadata;
using ODC.Modules.Identity.Auth.Sso.Commands.CompleteSso;
using ODC.Modules.Identity.Auth.Sso.Commands.StartSso;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Identity.Auth.Sso.Endpoints;

/// <summary>
/// The first step of a sign-in at the provider of an organization, in place of the password.
/// </summary>
internal static class SsoEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/auth/sso</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapSso(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/auth/sso")
            .WithTags("Auth")
            .WorksDuringMaintenance("the sign-in at the provider of an organization")
            .MapEndpoint<ListSsoProvidersEndpoint>()
            .MapEndpoint<StartSsoEndpoint>()
            .MapEndpoint<CompleteSsoEndpoint>()
            .MapEndpoint<GetSamlServiceMetadataEndpoint>()
            .MapEndpoint<CompleteSamlEndpoint>();
}
