using ODC.Modules.Documents.Resolutions.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Resolutions.Dtos;

/// <summary>
/// The part of one person in a resolution.
/// </summary>
/// <param name="Person">The person.</param>
/// <param name="Position">Their position now.</param>
/// <param name="Part">What is asked of them.</param>
/// <param name="State">Where their part stands.</param>
/// <param name="ReportText">What they reported.</param>
/// <param name="ReportedAt">When they reported.</param>
/// <param name="ReportedBy">The substitute who reported in their place, if one did.</param>
/// <param name="DecidedBy">Who accepted or returned the report.</param>
/// <param name="DecidedAt">When it was decided.</param>
/// <param name="ReturnReason">Why it was returned.</param>
/// <param name="Answers">The documents the report names, those the reader sees.</param>
/// <param name="CanReport">Whether the reader reports about this part now.</param>
public sealed record ResolutionAssigneeDto(
    UserRefDto Person,
    string? Position,
    ResolutionPart Part,
    ResolutionPartState State,
    string? ReportText,
    DateTimeOffset? ReportedAt,
    UserRefDto? ReportedBy,
    UserRefDto? DecidedBy,
    DateTimeOffset? DecidedAt,
    string? ReturnReason,
    IReadOnlyList<ResolutionAnswerDto> Answers,
    bool CanReport);
