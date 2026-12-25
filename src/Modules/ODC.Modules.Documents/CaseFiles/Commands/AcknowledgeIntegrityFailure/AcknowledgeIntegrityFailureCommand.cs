using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;

/// <summary>
/// Acknowledges that a stored file of a document is lost or changed.
/// </summary>
/// <param name="DocumentId">The document.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles, Permissions.Documents.Destroy)]
public sealed record AcknowledgeIntegrityFailureCommand(Guid DocumentId) : ICommand<Result>;
