using ODC.Modules.Integrations.Webhooks.Commands.CreateWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.DeleteWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.RetryWebhookDelivery;
using ODC.Modules.Integrations.Webhooks.Commands.RotateWebhookSecret;
using ODC.Modules.Integrations.Webhooks.Commands.TestWebhook;
using ODC.Modules.Integrations.Webhooks.Commands.UpdateWebhook;
using ODC.Modules.Integrations.Webhooks.Queries.ListWebhookDeliveries;
using ODC.Modules.Integrations.Webhooks.Queries.ListWebhooks;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Integrations.Webhooks.Endpoints;

/// <summary>
/// The webhooks of an organization and the log of their deliveries.
/// </summary>
internal static class WebhooksEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/integrations/webhooks</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapWebhooks(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/integrations/webhooks")
            .WithTags("Webhooks")
            .RequirePermission(Permissions.Integrations.Manage)
            .MapEndpoint<ListWebhooksEndpoint>()
            .MapEndpoint<CreateWebhookEndpoint>()
            .MapEndpoint<UpdateWebhookEndpoint>()
            .MapEndpoint<DeleteWebhookEndpoint>()
            .MapEndpoint<RotateWebhookSecretEndpoint>()
            .MapEndpoint<TestWebhookEndpoint>()
            .MapEndpoint<ListWebhookDeliveriesEndpoint>()
            .MapEndpoint<RetryWebhookDeliveryEndpoint>();
}
