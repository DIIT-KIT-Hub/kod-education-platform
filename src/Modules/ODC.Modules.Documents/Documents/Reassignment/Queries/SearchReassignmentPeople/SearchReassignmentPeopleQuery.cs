using ODC.SharedKernel.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.SearchReassignmentPeople;

/// <summary>
/// Finds the people of a replacement.
/// </summary>
/// <param name="Term">A part of the name.</param>
/// <param name="Awaited">Whether to find those the user's documents wait for (who may have left), instead of who works here.</param>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record SearchReassignmentPeopleQuery(string? Term, bool Awaited) : IQuery<IReadOnlyList<UserLookupItemDto>>;
