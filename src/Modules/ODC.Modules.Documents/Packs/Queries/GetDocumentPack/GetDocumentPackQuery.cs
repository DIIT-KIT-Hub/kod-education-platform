using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Packs.Queries.GetDocumentPack;

/// <summary>
/// Shows what installing a pack would create and what it would leave out.
/// </summary>
/// <param name="Id">The pack.</param>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record GetDocumentPackQuery(string Id) : IQuery<Result<DocumentPackPreviewDto>>;
