using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Commands.DeleteSignerGroup;

/// <summary>
/// Deletes a group of signers no route waits for.
/// </summary>
/// <param name="Id">The group.</param>
[RequirePermission(Permissions.Documents.ManageRoutes)]
public sealed record DeleteSignerGroupCommand(Guid Id) : ICommand<Result>;
