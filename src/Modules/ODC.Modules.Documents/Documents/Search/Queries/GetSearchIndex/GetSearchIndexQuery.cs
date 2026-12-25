using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Search.Queries.GetSearchIndex;

/// <summary>
/// Asks how far the files of the documents the user manages are indexed.
/// </summary>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record GetSearchIndexQuery : IQuery<Result<SearchIndexDto>>;
