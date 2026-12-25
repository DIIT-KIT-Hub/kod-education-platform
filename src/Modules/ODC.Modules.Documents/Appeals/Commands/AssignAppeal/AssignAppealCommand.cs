using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.AssignAppeal;

/// <summary>
/// Gives an appeal to a unit and a person, and says whether the work on it is watched.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="UnitId">The unit that answers it.</param>
/// <param name="ExecutorId">Who carries it out.</param>
/// <param name="IsControlled">Whether the work on it is watched.</param>
/// <param name="Note">What the person should know.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record AssignAppealCommand(Guid Id, Guid UnitId, Guid? ExecutorId, bool IsControlled, string? Note, int Revision) : ICommand<Result>;
