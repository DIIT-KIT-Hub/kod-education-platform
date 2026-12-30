using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Commands.UpdateSignerGroup;

/// <summary>
/// Changes a group of signers.
/// </summary>
/// <param name="Id">The group.</param>
/// <param name="Name">The name.</param>
/// <param name="MemberIds">The people.</param>
/// <param name="Revision">The revision the change was made from; <see langword="null"/> for a change made from no form.</param>
[RequirePermission(Permissions.Documents.ManageRoutes)]
public sealed record UpdateSignerGroupCommand(Guid Id, string Name, IReadOnlyList<Guid> MemberIds, string? Revision = null) : ICommand<Result>;
