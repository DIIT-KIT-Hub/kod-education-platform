using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.RejectDocument;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Reason">Why the signer declines.</param>
[RequirePermission(Permissions.Documents.Sign, Permissions.Documents.Seal)]
public sealed record RejectDocumentCommand(Guid Id, string Reason) : ICommand<Result>;
