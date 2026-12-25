using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

/// <summary>
/// Lists the packs with their latest installation in this organization.
/// </summary>
[RequirePermission(Permissions.Documents.ManageTypes)]
public sealed record ListDocumentPacksQuery : IQuery<IReadOnlyList<DocumentPackDto>>;
