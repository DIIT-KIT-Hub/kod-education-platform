using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Commands.DeclineApproval;

/// <summary>
/// Declines to approve a document: it goes back to its author like one a signer refused.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="ShownSending">When the document the person was shown had been sent.</param>
/// <param name="Reason">Why.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DeclineApprovalCommand(Guid Id, DateTimeOffset ShownSending, string Reason) : ICommand<Result>;
