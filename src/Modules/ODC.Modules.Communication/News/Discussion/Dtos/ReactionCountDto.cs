using ODC.Platform.Shared.Domain.Reactions;

namespace ODC.Modules.Communication.News.Discussion.Dtos;

/// <summary>
/// How many readers chose an emotion.
/// </summary>
/// <param name="Kind">The emotion.</param>
/// <param name="Count">The number of readers.</param>
public sealed record ReactionCountDto(ReactionKind Kind, int Count);
