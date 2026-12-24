using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.AcknowledgeDocument;

/// <summary>
/// Records the acknowledgement; the next stage opens, or the route completes.
/// </summary>
/// <param name="decisions">Records decisions made without a signature.</param>
internal sealed class AcknowledgeDocumentHandler(RouteDecisions decisions) : IRequestHandler<AcknowledgeDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(AcknowledgeDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return decisions.DecideAsync(
            request.Id,
            ParticipantRole.Acknowledge,
            request.ShownSending,
            static (document, me, actedFor, moment) => document.Acknowledge(me, moment, actedFor),
            AuditActions.DocumentAcknowledged,
            cancellationToken);
    }
}
