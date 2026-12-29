using ODC.Modules.People.Audit.Queries.GetAuditEntry;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Audit.Endpoints;

/// <summary>
/// The audit trail.
/// </summary>
internal static class AuditEntriesEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/audit-entries</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapAuditEntries(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/audit-entries")
            .WithTags("AuditEntries")
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Audit.View)
            .MapEndpoint<ListAuditEntriesEndpoint>()
            .MapEndpoint<GetAuditEntryEndpoint>();
}
