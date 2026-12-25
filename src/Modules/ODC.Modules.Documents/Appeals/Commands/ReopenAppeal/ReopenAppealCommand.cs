using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.ReopenAppeal;

/// <summary>
/// Takes an answered, closed or sent on appeal back to work; its deadline stays.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Reason">Why.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record ReopenAppealCommand(Guid Id, string Reason, int Revision) : ICommand<Result>;
