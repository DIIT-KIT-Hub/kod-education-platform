using ODC.Modules.Documents.Appeals.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.SetAsideAppeal;

/// <summary>
/// Leaves an appeal without consideration as the head of the organization decided.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Decision">The decision.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record SetAsideAppealCommand(Guid Id, AppealSettingAside Decision, int Revision) : ICommand<Result>;
