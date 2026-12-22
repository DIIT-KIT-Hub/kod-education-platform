namespace ODC.Modules.Communication.News.Discussion.Dtos;

/// <summary>
/// The next part of the replies of one thread, in the order they were written (a flat list: the comment a reply answers may
/// be in an earlier part).
/// </summary>
/// <param name="Replies">The replies at any depth of the thread, oldest first; none carries its own branch.</param>
/// <param name="MoreAfter">Where the next part begins, or <see langword="null"/> after the last one.</param>
public sealed record NewsRepliesDto(IReadOnlyList<NewsCommentDto> Replies, string? MoreAfter);
