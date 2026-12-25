namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Whom a comment to a document concerns, for the notification about it: never its text.
/// </summary>
/// <param name="RegistrationNumber">The registration number of the document.</param>
/// <param name="Title">The title as the author reads it.</param>
/// <param name="AuthorId">The author of the document; <see langword="null"/> when they see it no more (they left the
/// organization).</param>
/// <param name="SentTitle">The title as the people of the route were sent it (another one while the author corrects the
/// document).</param>
/// <param name="Participants">The people of the route who see the document and the comment, the author aside.</param>
public sealed record DocumentCommentFactsDto(
    string? RegistrationNumber,
    string Title,
    Guid? AuthorId,
    string SentTitle,
    IReadOnlyList<Guid> Participants);
