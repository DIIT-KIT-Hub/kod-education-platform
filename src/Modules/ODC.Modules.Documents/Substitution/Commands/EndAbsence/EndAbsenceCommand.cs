using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Substitution.Commands.EndAbsence;

/// <summary>
/// Ends an absence before its last day, or calls it off.
/// </summary>
/// <param name="MemberId">Who is away.</param>
/// <param name="Id">The absence.</param>
[NoPermission("One's own absence; somebody else's needs users.manage where they work (AbsenceDesk, checked in the handler).")]
public sealed record EndAbsenceCommand(Guid MemberId, Guid Id) : ICommand<Result>;
