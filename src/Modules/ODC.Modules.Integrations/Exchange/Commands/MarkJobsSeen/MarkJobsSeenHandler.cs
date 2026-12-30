using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Commands.MarkJobsSeen;

/// <summary>
/// Handles <see cref="MarkJobsSeenCommand"/>: the menu counts the jobs no longer, and what the person was told about them is
/// read.
/// </summary>
/// <param name="desk">The person's jobs.</param>
/// <param name="currentUser">The person.</param>
/// <param name="domainEvents">Tells the notifications.</param>
internal sealed class MarkJobsSeenHandler(IJobDesk desk, ICurrentUser currentUser, DomainEvents domainEvents) : IRequestHandler<MarkJobsSeenCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(MarkJobsSeenCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var ids = request.Ids.Distinct().ToList();
        await desk.MarkSeenAsync(ids, cancellationToken);
        if (currentUser.Id is { } me)
        {
            ids.ForEach(id => domainEvents.Raise(new JobSeen(me, id)));
        }

        return Result.Success();
    }
}
