using ODC.Modules.Documents.Substitution.Dtos;

namespace ODC.Modules.Documents.Substitution.Queries.ListAbsences;

/// <summary>
/// The present and planned absences of a person, and those they stand in for.
/// </summary>
/// <param name="Absences">When they are away.</param>
/// <param name="StandsInFor">Whom they act for, and when.</param>
public sealed record MemberAbsencesDto(IReadOnlyList<AbsenceDto> Absences, IReadOnlyList<AbsenceDto> StandsInFor);
