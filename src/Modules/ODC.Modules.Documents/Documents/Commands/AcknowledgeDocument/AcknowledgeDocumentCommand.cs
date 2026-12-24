using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;

/// <summary>
/// Confirms that the person has read a document.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="ShownSending">When the document the person was shown had been sent.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record AcknowledgeDocumentCommand(Guid Id, DateTimeOffset ShownSending) : ICommand<Result>;
