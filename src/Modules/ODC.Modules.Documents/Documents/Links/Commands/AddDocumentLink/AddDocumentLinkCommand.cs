using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;

/// <summary>
/// Links a document the user may change to another one they see.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="ToId">The other document.</param>
/// <param name="Kind">What the document is to the other one.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record AddDocumentLinkCommand(Guid DocumentId, Guid ToId, DocumentLinkKind Kind) : ICommand<Result<Guid>>;
