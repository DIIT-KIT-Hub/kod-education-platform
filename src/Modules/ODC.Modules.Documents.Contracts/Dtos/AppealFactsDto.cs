namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// What the notifications about a citizen's appeal need to know of it. The applicant is not among it.
/// </summary>
/// <param name="Index">The registration index.</param>
/// <param name="Subject">What it is about.</param>
/// <param name="IsOpen">Whether it still waits for an answer.</param>
/// <param name="IsOverdue">Whether its deadline passed.</param>
/// <param name="DueOn">The Kyiv day of the deadline.</param>
/// <param name="ReturnBy">The last day to return it to the applicant, while it is to be returned.</param>
/// <param name="ReviewBy">The last day to send it on or to return it for want of data, while nobody looked at it yet.</param>
/// <param name="NoticeBy">The last day to tell of an extension of a request, while that is still possible.</param>
/// <param name="ExecutorId">Who carries it out, while they work in the organization.</param>
/// <param name="Managers">Who watches over it: the registrar and whoever assigned it, else the keepers of the unit's appeals.</param>
/// <param name="Substitutes">Who stands in today for the executor.</param>
public sealed record AppealFactsDto(
    string Index,
    string Subject,
    bool IsOpen,
    bool IsOverdue,
    DateOnly DueOn,
    DateOnly? ReturnBy,
    DateOnly? ReviewBy,
    DateOnly? NoticeBy,
    Guid? ExecutorId,
    IReadOnlyList<Guid> Managers,
    IReadOnlyList<DocumentSubstituteDto> Substitutes);
