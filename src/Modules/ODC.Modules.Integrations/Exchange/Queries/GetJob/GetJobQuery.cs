using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Queries.GetJob;

/// <summary>
/// One of the person's own jobs with its report.
/// </summary>
/// <param name="Id">The job.</param>
[NoPermission("One's own jobs, whatever one may do now: what one's own file said. A prepared file asks for the rights again as it is given.")]
public sealed record GetJobQuery(Guid Id) : IQuery<Result<JobDto>>;
