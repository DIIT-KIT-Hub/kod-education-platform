namespace ODC.Modules.Communication.News.Commands.RecordNewsView;

/// <summary>
/// The view counter of an article after a view was recorded.
/// </summary>
/// <param name="ViewCount">How many readers opened the article.</param>
public sealed record NewsViewCountDto(int ViewCount);
