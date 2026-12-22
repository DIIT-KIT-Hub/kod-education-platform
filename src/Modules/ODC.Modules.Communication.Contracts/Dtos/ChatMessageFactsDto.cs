namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// A new chat message, as a notification tells about it.
/// </summary>
/// <param name="Title">The chat's title; a one-to-one chat is called after the person who writes.</param>
/// <param name="Text">The plain text of the message (empty for a message of files only).</param>
/// <param name="Members">The members of the chat who are told of it: those who may use chats now.</param>
public sealed record ChatMessageFactsDto(string Title, string Text, IReadOnlyList<Guid> Members);
