using ODC.Modules.Communication.News.Queries.ListNewsCategories;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Communication.News.Endpoints;

/// <summary>
/// The categories of the cabinet's news.
/// </summary>
internal static class NewsCategoriesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/news-categories</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapNewsCategories(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/news-categories")
            .WithTags("News")
            .MapEndpoint<ListNewsCategoriesEndpoint>();
}
