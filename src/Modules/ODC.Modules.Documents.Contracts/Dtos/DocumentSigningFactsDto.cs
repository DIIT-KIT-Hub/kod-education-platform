namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Where the signing of a document stands.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Stage">The stage of the signing.</param>
/// <param name="AuthorId">The author.</param>
/// <param name="AwaitingSigners">The signers whose signature it waits for now and who see it (a former member only on a
/// route a member put them on after they left).</param>
/// <param name="SubmittedAt">When it was submitted for signing the last time.</param>
/// <param name="CompletedAt">When it was signed or rejected.</param>
/// <param name="RejectionComment">The reason of the latest rejection, when it was rejected.</param>
/// <param name="AuthorSeesIt">Whether the author still sees it (not when they left the organization: what they wrote
/// as a member is no longer theirs to read).</param>
public sealed record DocumentSigningFactsDto(
    Guid Id,
    string RegistrationNumber,
    string Title,
    string? Description,
    DocumentSigningStage Stage,
    Guid AuthorId,
    IReadOnlyList<Guid> AwaitingSigners,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? CompletedAt,
    string? RejectionComment,
    bool AuthorSeesIt);
