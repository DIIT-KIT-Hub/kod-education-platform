using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Acquaintance.Queries.SearchAcquaintanceRecipients;

/// <summary>
/// Finds what the recipients of a round may be chosen by: units, positions, groups and people of the organization.
/// </summary>
/// <param name="Term">A part of a name, two letters at least.</param>
[RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)]
public sealed record SearchAcquaintanceRecipientsQuery(string? Term) : IQuery<IReadOnlyList<RecipientOptionDto>>;
