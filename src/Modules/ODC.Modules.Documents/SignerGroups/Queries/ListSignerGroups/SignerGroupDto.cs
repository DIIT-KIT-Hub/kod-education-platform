using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.SignerGroups.Queries.ListSignerGroups;

/// <summary>
/// A group of signers.
/// </summary>
/// <param name="Id">The group.</param>
/// <param name="Name">The name.</param>
/// <param name="Members">Its people in the order of names.</param>
/// <param name="Revision">The revision a change of the group names.</param>
public sealed record SignerGroupDto(Guid Id, string Name, IReadOnlyList<UserLookupItemDto> Members, string Revision);
