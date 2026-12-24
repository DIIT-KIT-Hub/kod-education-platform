using ODC.Modules.Documents.Documents.Packages.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Packages.Queries.ListAnnexes;

/// <summary>
/// Lists the annexes of a document in their order.
/// </summary>
/// <param name="DocumentId">The main document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListAnnexesQuery(Guid DocumentId) : IQuery<Result<IReadOnlyList<AnnexDto>>>;
