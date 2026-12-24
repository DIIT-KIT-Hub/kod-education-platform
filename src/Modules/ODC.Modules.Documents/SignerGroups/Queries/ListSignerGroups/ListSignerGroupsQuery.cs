using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;

/// <summary>
/// Lists the groups of signers with their people, for those who keep them.
/// </summary>
[RequirePermission(Permissions.Documents.ManageRoutes)]
public sealed record ListSignerGroupsQuery : IQuery<IReadOnlyList<SignerGroupDto>>;
