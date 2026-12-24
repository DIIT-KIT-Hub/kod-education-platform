using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.ApproveDocument;

/// <summary>
/// Records the approval; the next stage opens, or the route completes.
/// </summary>
/// <param name="decisions">Records decisions made without a signature.</param>
internal sealed class ApproveDocumentHandler(RouteDecisions decisions) : IRequestHandler<ApproveDocumentCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(ApproveDocumentCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return decisions.DecideAsync(
            request.Id,
            ParticipantRole.Approve,
            request.ShownSending,
            (document, me, moment) => document.Approve(me, request.Comment, moment),
            AuditActions.DocumentApproved,
            cancellationToken);
    }
}
