using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.ListDocumentTags;

/// <summary>
/// The tags of the documents the user sees that begin with a text, the most used first. A guest is offered none.
/// </summary>
/// <param name="Term">The beginning of the tag (none: the most used ones).</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ListDocumentTagsQuery(string? Term) : IQuery<IReadOnlyList<string>>;
