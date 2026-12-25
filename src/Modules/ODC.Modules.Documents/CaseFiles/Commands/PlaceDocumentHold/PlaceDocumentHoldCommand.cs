using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;

/// <summary>
/// Forbids to destroy a finished document, and so the case it lies in.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Reason">The reason.</param>
[RequirePermission(Permissions.Documents.Destroy)]
public sealed record PlaceDocumentHoldCommand(Guid DocumentId, string Reason) : ICommand<Result>;
