namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Where a document stands on its route.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Description">The description.</param>
/// <param name="Stage">The stage of the signing.</param>
/// <param name="AuthorId">The author.</param>
/// <param name="AwaitingSigners">The signers whose signature it waits for now and who see it (a former member only on a
/// route a member put them on after they left; the same goes for the three lists below).</param>
/// <param name="AwaitingApprovers">The people whose approval it waits for now.</param>
/// <param name="AwaitingReaders">The people it waits for to confirm that they have read it.</param>
/// <param name="Informed">The people it was sent to for information, whose stage has opened.</param>
/// <param name="SubmittedAt">When it was submitted for signing the last time.</param>
/// <param name="CompletedAt">When it was signed, approved or rejected.</param>
/// <param name="RejectionComment">The reason of the latest rejection, when it was rejected.</param>
/// <param name="AuthorSeesIt">Whether the author still sees it (not when they left the organization: what they wrote
/// as a member is no longer theirs to read).</param>
/// <param name="Substitutes">Who stands in today for the people it waits for: they are asked too.</param>
/// <param name="AwaitingSealers">The people it waits for to put the seal of the organization.</param>
/// <param name="Participants">Everybody on its route who sees it, whatever their role and decision.</param>
public sealed record DocumentSigningFactsDto(
    Guid Id,
    string? RegistrationNumber,
    string Title,
    string? Description,
    DocumentSigningStage Stage,
    Guid AuthorId,
    IReadOnlyList<Guid> AwaitingSigners,
    IReadOnlyList<Guid> AwaitingApprovers,
    IReadOnlyList<Guid> AwaitingReaders,
    IReadOnlyList<Guid> Informed,
    DateTimeOffset? SubmittedAt,
    DateTimeOffset? CompletedAt,
    string? RejectionComment,
    bool AuthorSeesIt,
    IReadOnlyList<DocumentSubstituteDto>? Substitutes = null,
    IReadOnlyList<Guid>? AwaitingSealers = null,
    IReadOnlyList<Guid>? Participants = null);
