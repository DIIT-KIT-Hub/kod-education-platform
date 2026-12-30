using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Queries.CountUnseenJobs;

/// <summary>
/// How many of one's own exports and imports ended and were not seen yet: the number beside the page in the menu.
/// </summary>
[NoPermission("One's own jobs.")]
public sealed record CountUnseenJobsQuery : IQuery<Result<UnseenJobsDto>>;
