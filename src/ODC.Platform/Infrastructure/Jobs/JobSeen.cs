using ODC.SharedKernel.Events;

namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// The owner of a job looked at its result: what they were told about it is read.
/// </summary>
/// <param name="UserId">The owner.</param>
/// <param name="JobId">The job.</param>
public sealed record JobSeen(Guid UserId, Guid JobId) : IDomainEvent;
