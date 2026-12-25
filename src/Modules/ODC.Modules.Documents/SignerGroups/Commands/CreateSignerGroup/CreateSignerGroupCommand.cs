using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Commands.CreateSignerGroup;

/// <summary>
/// Adds a group of signers.
/// </summary>
/// <param name="Name">The name.</param>
/// <param name="MemberIds">The people.</param>
[RequirePermission(Permissions.Documents.ManageRoutes)]
public sealed record CreateSignerGroupCommand(string Name, IReadOnlyList<Guid> MemberIds) : ICommand<Result<Guid>>;
