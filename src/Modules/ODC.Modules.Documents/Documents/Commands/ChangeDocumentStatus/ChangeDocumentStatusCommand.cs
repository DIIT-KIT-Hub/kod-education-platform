using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Status">The target state: in signing, draft or archived.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ChangeDocumentStatusCommand(Guid Id, DocumentStatus Status) : ICommand<Result>;
