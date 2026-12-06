using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Models;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// The units the current user may register documents in.
/// </summary>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ListAuthorUnitsQuery : IQuery<IReadOnlyList<UnitOptionDto>>;
