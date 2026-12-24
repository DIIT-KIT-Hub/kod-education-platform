using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.ApproveDocument;

/// <summary>
/// Agrees with a document without a signature.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="ShownSending">When the document the person was shown had been sent.</param>
/// <param name="Comment">What the approver adds, if anything.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ApproveDocumentCommand(Guid Id, DateTimeOffset ShownSending, string? Comment) : ICommand<Result>;
