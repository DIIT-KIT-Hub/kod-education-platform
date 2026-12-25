using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Substitution.Queries.ListAbsences;

/// <summary>
/// Asks when a person is away and whom they stand in for.
/// </summary>
/// <param name="MemberId">The person.</param>
[NoPermission("One's own absences; somebody else's need users.manage where they work (AbsenceDesk, checked in the handler).")]
public sealed record ListAbsencesQuery(Guid MemberId) : IQuery<Result<MemberAbsencesDto>>;
