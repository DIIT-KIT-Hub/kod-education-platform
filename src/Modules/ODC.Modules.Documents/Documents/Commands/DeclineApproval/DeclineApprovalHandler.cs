using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Commands.DeclineApproval;

/// <summary>
/// Records the refusal and tells the author.
/// </summary>
/// <param name="decisions">Records decisions made without a signature.</param>
internal sealed class DeclineApprovalHandler(RouteDecisions decisions) : IRequestHandler<DeclineApprovalCommand, Result>
{
    /// <inheritdoc />
    public Task<Result> HandleAsync(DeclineApprovalCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return decisions.DecideAsync(
            request.Id,
            ParticipantRole.Approve,
            request.ShownSending,
            (document, me, actedFor, moment) => document.DeclineApproval(me, request.Reason, moment, actedFor),
            AuditActions.DocumentApprovalDeclined,
            cancellationToken);
    }
}
