using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;

/// <summary>
/// Removes a link made from a document the user may change.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="LinkId">The link.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record RemoveDocumentLinkCommand(Guid DocumentId, Guid LinkId) : ICommand<Result>;
