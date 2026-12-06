namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// A reply in the discussion of an article, as a notification tells about it.
/// </summary>
/// <param name="ArticleTitle">The article's title.</param>
/// <param name="ArticleSlug">The article's address name.</param>
/// <param name="Body">The reply's text.</param>
public sealed record NewsReplyFactsDto(string ArticleTitle, string ArticleSlug, string Body);
