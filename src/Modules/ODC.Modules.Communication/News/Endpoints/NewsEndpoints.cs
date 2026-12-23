using ODC.Modules.Communication.News.Commands.CreateNewsArticle;
using ODC.Modules.Communication.News.Commands.DeleteNewsArticle;
using ODC.Modules.Communication.News.Commands.RecordNewsView;
using ODC.Modules.Communication.News.Commands.UpdateNewsArticle;
using ODC.Modules.Communication.News.Commands.UpdateNewsCover;
using ODC.Modules.Communication.News.Queries.GetNewsArticle;
using ODC.Modules.Communication.News.Queries.ListNews;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Communication.News.Endpoints;

/// <summary>
/// The cabinet's news: every signed-in person reads them, whoever holds <c>news.manage</c> writes them.
/// </summary>
internal static class NewsEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/news</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapNews(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/news")
            .WithTags("News")
            .MapEndpoint<ListNewsEndpoint>()
            .MapEndpoint<GetNewsArticleBySlugEndpoint>()
            .MapEndpoint<GetNewsArticleForEditEndpoint>()
            .MapEndpoint<CreateNewsArticleEndpoint>()
            .MapEndpoint<UpdateNewsArticleEndpoint>()
            .MapEndpoint<UpdateNewsCoverEndpoint>()
            .MapEndpoint<DeleteNewsArticleEndpoint>()
            .MapEndpoint<RecordNewsViewEndpoint>();
}
