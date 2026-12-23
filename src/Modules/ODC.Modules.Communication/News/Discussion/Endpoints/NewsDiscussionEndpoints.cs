using ODC.Modules.Communication.News.Discussion.Commands.CommentOnNews;
using ODC.Modules.Communication.News.Discussion.Commands.DeleteNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.EditNewsComment;
using ODC.Modules.Communication.News.Discussion.Commands.ReactToNews;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsDiscussion;
using ODC.Modules.Communication.News.Discussion.Queries.GetNewsReplies;
using ODC.Platform.Endpoints;

namespace ODC.Modules.Communication.News.Discussion.Endpoints;

/// <summary>
/// The discussion under an article: comments and reactions, open to every signed-in person.
/// </summary>
internal static class NewsDiscussionEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/news/{articleId}</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapNewsDiscussion(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/news/{{articleId:guid}}")
            .WithTags("NewsDiscussion")
            .MapEndpoint<GetNewsDiscussionEndpoint>()
            .MapEndpoint<GetNewsRepliesEndpoint>()
            .MapEndpoint<CommentOnNewsEndpoint>()
            .MapEndpoint<EditNewsCommentEndpoint>()
            .MapEndpoint<DeleteNewsCommentEndpoint>()
            .MapEndpoint<ReactToNewsEndpoint>()
            .MapEndpoint<ReactToNewsCommentEndpoint>();
}
