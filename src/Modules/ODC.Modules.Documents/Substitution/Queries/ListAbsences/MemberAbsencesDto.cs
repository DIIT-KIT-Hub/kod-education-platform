using ODC.Modules.Documents.Substitution.Dtos;

namespace ODC.Modules.Documents.Substitution.Queries.ListAbsences;

/// <summary>
/// The present and planned absences of a person, and those they stand in for.
/// </summary>
/// <param name="Absences">When they are away.</param>
/// <param name="StandsInFor">Whom they act for, and when.</param>
/// <param name="CanRecord">Whether the reader may name a substitute for them: not for a person with more rights than their own.</param>
public sealed record MemberAbsencesDto(IReadOnlyList<AbsenceDto> Absences, IReadOnlyList<AbsenceDto> StandsInFor, bool CanRecord);
