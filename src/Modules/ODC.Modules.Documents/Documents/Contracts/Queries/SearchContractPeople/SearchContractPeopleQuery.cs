using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.SearchContractPeople;

/// <summary>
/// Finds people of the organization who may be responsible for a contract.
/// </summary>
/// <param name="Term">A part of the name.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage)]
public sealed record SearchContractPeopleQuery(string? Term) : IQuery<IReadOnlyList<UserLookupItemDto>>;
