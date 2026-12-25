using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;

/// <summary>
/// Makes the act that annuls a completed document and sends it to everybody whose signature (or approval) stands on it.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Reason">Why it is annulled.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record StartAnnulmentCommand(Guid DocumentId, string Reason) : ICommand<Result<Guid>>;
