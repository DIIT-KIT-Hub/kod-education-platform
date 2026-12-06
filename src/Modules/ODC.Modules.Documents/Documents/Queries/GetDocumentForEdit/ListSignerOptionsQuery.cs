using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// Active users to add to a signing route (at least two letters of a name or e-mail).
/// </summary>
/// <param name="Term">The search text.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ListSignerOptionsQuery(string Term) : IQuery<IReadOnlyList<UserLookupItemDto>>;
