using ODC.Platform.Infrastructure.Jobs;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Integrations.Exchange.Queries.ListJobs;

/// <summary>
/// The person's own exports and imports in this organization, the newest first.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="PageSize">How many jobs it has.</param>
/// <param name="Direction">Only the exports, or only the imports.</param>
[NoPermission("One's own jobs; the kind's permission is asked by the desk.")]
public sealed record ListJobsQuery(int? Page = null, int? PageSize = null, JobDirection? Direction = null) : IQuery<Result<PagedResult<JobDto>>>;
