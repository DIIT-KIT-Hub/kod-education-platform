using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Substitution.Commands.RecordAbsence;

/// <summary>
/// Records the days a person is away and who acts for them.
/// </summary>
/// <param name="MemberId">Who is away.</param>
/// <param name="SubstituteId">Who acts for them.</param>
/// <param name="StartsOn">The first day.</param>
/// <param name="EndsOn">The last day.</param>
/// <param name="Note">A note.</param>
[NoPermission("One's own absence; somebody else's needs users.manage where they work (AbsenceDesk, checked in the handler).")]
public sealed record RecordAbsenceCommand(Guid MemberId, Guid SubstituteId, DateOnly StartsOn, DateOnly EndsOn, string? Note) : ICommand<Result<Guid>>;
