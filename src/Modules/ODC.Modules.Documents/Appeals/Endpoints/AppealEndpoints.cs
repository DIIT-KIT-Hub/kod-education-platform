using ODC.Modules.Documents.Appeals.Commands.AssignAppeal;
using ODC.Modules.Documents.Appeals.Commands.CloseAppeal;
using ODC.Modules.Documents.Appeals.Commands.CreateAppealTopic;
using ODC.Modules.Documents.Appeals.Commands.CreateNonWorkingDay;
using ODC.Modules.Documents.Appeals.Commands.DeleteAppealTopic;
using ODC.Modules.Documents.Appeals.Commands.DeleteNonWorkingDay;
using ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;
using ODC.Modules.Documents.Appeals.Commands.ExtendAppeal;
using ODC.Modules.Documents.Appeals.Commands.LinkAppealAnswer;
using ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;
using ODC.Modules.Documents.Appeals.Commands.PlanAppealReturn;
using ODC.Modules.Documents.Appeals.Commands.RedirectAppeal;
using ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;
using ODC.Modules.Documents.Appeals.Commands.ReturnAppeal;
using ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;
using ODC.Modules.Documents.Appeals.Commands.ShortenAppeal;
using ODC.Modules.Documents.Appeals.Commands.UnlinkAppealAnswer;
using ODC.Modules.Documents.Appeals.Commands.UnlinkAppealFile;
using ODC.Modules.Documents.Appeals.Commands.UpdateAppealTopic;
using ODC.Modules.Documents.Appeals.Commands.UpdateNonWorkingDay;
using ODC.Modules.Documents.Appeals.Queries.ExportAppealReport;
using ODC.Modules.Documents.Appeals.Queries.FindAppealDuplicates;
using ODC.Modules.Documents.Appeals.Queries.GetAppeal;
using ODC.Modules.Documents.Appeals.Queries.GetAppealDeadline;
using ODC.Modules.Documents.Appeals.Queries.GetAppealOptions;
using ODC.Modules.Documents.Appeals.Queries.GetAppealReport;
using ODC.Modules.Documents.Appeals.Queries.ListAppealTopics;
using ODC.Modules.Documents.Appeals.Queries.ListNonWorkingDays;
using ODC.Modules.Documents.Appeals.Queries.SearchAppealExecutors;
using ODC.Modules.Documents.Appeals.Queries.SearchAppeals;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Appeals.Endpoints;

/// <summary>
/// The citizens' appeals: their register, what is done with each, their report, the topics and the days nobody works.
/// </summary>
internal static class AppealEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/appeals</c>, <c>/api/v1/appeal-topics</c> and <c>/api/v1/non-working-days</c>. An executor has no
    /// permission of the appeals: whoever opens documents may ask, and the handlers show each person only what is theirs.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAppeals(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup($"{ApiRoutes.Root}/appeals")
            .WithTags("Appeals")
            .RequirePermission(Permissions.Documents.View, Permissions.Appeals.View, Permissions.Appeals.Manage)
            .MapEndpoint<RegisterAppealEndpoint>()
            .MapEndpoint<AssignAppealEndpoint>()
            .MapEndpoint<ExtendAppealEndpoint>()
            .MapEndpoint<ShortenAppealEndpoint>()
            .MapEndpoint<PlanAppealReturnEndpoint>()
            .MapEndpoint<ReturnAppealEndpoint>()
            .MapEndpoint<SetAsideAppealEndpoint>()
            .MapEndpoint<RedirectAppealEndpoint>()
            .MapEndpoint<LinkAppealAnswerEndpoint>()
            .MapEndpoint<UnlinkAppealAnswerEndpoint>()
            .MapEndpoint<CloseAppealEndpoint>()
            .MapEndpoint<ReopenAppealEndpoint>()
            .MapEndpoint<EraseAppealApplicantEndpoint>()
            .MapEndpoint<LinkAppealFileEndpoint>()
            .MapEndpoint<UnlinkAppealFileEndpoint>()
            .MapEndpoint<SearchAppealsEndpoint>()
            .MapEndpoint<FindAppealDuplicatesEndpoint>()
            .MapEndpoint<GetAppealDeadlineEndpoint>()
            .MapEndpoint<GetAppealOptionsEndpoint>()
            .MapEndpoint<SearchAppealExecutorsEndpoint>()
            .MapEndpoint<GetAppealEndpoint>()
            .MapEndpoint<GetAppealReportEndpoint>()
            .MapEndpoint<ExportAppealReportEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/appeal-topics")
            .WithTags("Appeals")
            .RequirePermission(Permissions.Appeals.Manage)
            .MapEndpoint<CreateAppealTopicEndpoint>()
            .MapEndpoint<UpdateAppealTopicEndpoint>()
            .MapEndpoint<DeleteAppealTopicEndpoint>()
            .MapEndpoint<ListAppealTopicsEndpoint>();

        endpoints.MapGroup($"{ApiRoutes.Root}/non-working-days")
            .WithTags("Appeals")
            .RequirePermission(Permissions.Appeals.Manage)
            .MapEndpoint<CreateNonWorkingDayEndpoint>()
            .MapEndpoint<UpdateNonWorkingDayEndpoint>()
            .MapEndpoint<DeleteNonWorkingDayEndpoint>()
            .MapEndpoint<ListNonWorkingDaysEndpoint>();
    }
}
