using ODC.Modules.Integrations.Scim.Connections.Services;
using ODC.Modules.Integrations.Scim.Protocol.Commands.CreateScimUser;
using ODC.Modules.Integrations.Scim.Protocol.Commands.PatchScimUser;
using ODC.Modules.Integrations.Scim.Protocol.Commands.RemoveScimUser;
using ODC.Modules.Integrations.Scim.Protocol.Commands.ReplaceScimUser;
using ODC.Modules.Integrations.Scim.Protocol.Queries.DescribeScimProvider;
using ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimResourceType;
using ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimSchema;
using ODC.Modules.Integrations.Scim.Protocol.Queries.GetScimUser;
using ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimResourceTypes;
using ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimSchemas;
using ODC.Modules.Integrations.Scim.Protocol.Queries.ListScimUsers;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;

namespace ODC.Modules.Integrations.Scim.Protocol.Endpoints;

/// <summary>
/// SCIM 2.0: the identity system of an organization keeps the accounts of its people.
/// </summary>
internal static class ScimEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/scim/v2</c>. Only the token of a connection gets in; neither a browser's cookies nor an API key counts
    /// here.
    /// </summary>
    /// <param name="endpoints">The endpoints.</param>
    public static void MapScim(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup(ScimAddress.Path)
            .WithTags("Scim")
            .WithMetadata(new ScimAttribute())
            .MapEndpoint<DescribeScimProviderEndpoint>()
            .MapEndpoint<ListScimResourceTypesEndpoint>()
            .MapEndpoint<GetScimResourceTypeEndpoint>()
            .MapEndpoint<ListScimSchemasEndpoint>()
            .MapEndpoint<GetScimSchemaEndpoint>()
            .MapEndpoint<ListScimUsersEndpoint>()
            .MapEndpoint<GetScimUserEndpoint>()
            .MapEndpoint<CreateScimUserEndpoint>()
            .MapEndpoint<ReplaceScimUserEndpoint>()
            .MapEndpoint<PatchScimUserEndpoint>()
            .MapEndpoint<RemoveScimUserEndpoint>();
}
