using ODC.Platform.Shared.Domain.Reactions;

namespace ODC.Modules.Communication.Chats.Dtos;

/// <summary>
/// The people who showed one emotion on a message.
/// </summary>
/// <param name="Kind">The emotion.</param>
/// <param name="UserIds">The people.</param>
public sealed record ChatReactionDto(ReactionKind Kind, IReadOnlyList<Guid> UserIds);
