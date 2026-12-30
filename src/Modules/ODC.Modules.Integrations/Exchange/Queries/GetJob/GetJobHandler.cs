using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Exchange.Queries.GetJob;

/// <summary>
/// Reads the job; one that is no longer worked on is seen with it, so the notification about it is read.
/// </summary>
/// <param name="desk">The person's jobs.</param>
/// <param name="currentUser">The person.</param>
/// <param name="domainEvents">Raises what the person has seen.</param>
internal sealed class GetJobHandler(IJobDesk desk, ICurrentUser currentUser, DomainEvents domainEvents) : IRequestHandler<GetJobQuery, Result<JobDto>>
{
    /// <inheritdoc />
    public async Task<Result<JobDto>> HandleAsync(GetJobQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var job = await desk.FindAsync(request.Id, cancellationToken);
        if (job is { IsSuccess: true, Value.State: not (JobState.Queued or JobState.Running) } && currentUser.Id is { } me)
        {
            domainEvents.Raise(new JobSeen(me, request.Id));
        }

        return job;
    }
}
