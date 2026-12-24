using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Deadlines.Queries.GetDocumentsOverview;

/// <summary>
/// Asks how the documents of the organizations the user manages documents in move along their routes.
/// </summary>
/// <param name="Days">The period of the finished documents: 30, 90 or 365 days.</param>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record GetDocumentsOverviewQuery(int Days) : IQuery<Result<DocumentsOverviewDto>>;
