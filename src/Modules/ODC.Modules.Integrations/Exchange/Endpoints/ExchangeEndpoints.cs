using ODC.Modules.Integrations.Exchange.Commands.ConfirmImport;
using ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;
using ODC.Modules.Integrations.Exchange.Commands.OrderImport;
using ODC.Modules.Integrations.Exchange.Commands.RemoveJob;
using ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;
using ODC.Modules.Integrations.Exchange.Queries.DownloadJobFile;
using ODC.Modules.Integrations.Exchange.Queries.ExportJobProblems;
using ODC.Modules.Integrations.Exchange.Queries.GetJob;
using ODC.Modules.Integrations.Exchange.Queries.ListJobs;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Integrations.Exchange.Endpoints;

/// <summary>
/// A person's own exports and imports made in the background.
/// </summary>
internal static class ExchangeEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/jobs</c> and <c>/api/v1/imports</c>: every address of the groups with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapExchange(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/jobs")
            .WithTags("Exchange")
            .MapEndpoint<ListJobsEndpoint>()
            .MapEndpoint<CountUnseenJobsEndpoint>()
            .MapEndpoint<MarkJobsSeenEndpoint>()
            .MapEndpoint<GetJobEndpoint>()
            .MapEndpoint<DownloadJobFileEndpoint>()
            .MapEndpoint<ExportJobProblemsEndpoint>()
            .MapEndpoint<ConfirmImportEndpoint>()
            .MapEndpoint<RemoveJobEndpoint>();
        endpoints.MapGroup($"{ApiRoutes.Root}/imports")
            .WithTags("Exchange")
            .MapEndpoint<OrderImportEndpoint>();
    }
}
