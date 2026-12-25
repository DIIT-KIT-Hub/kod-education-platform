using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SignerGroups.Queries.SearchGroupPeople;

/// <summary>
/// Finds people of the organization to put into a group.
/// </summary>
/// <param name="Term">A part of the name.</param>
[RequirePermission(Permissions.Documents.ManageRoutes)]
public sealed record SearchGroupPeopleQuery(string? Term) : IQuery<IReadOnlyList<UserLookupItemDto>>;
