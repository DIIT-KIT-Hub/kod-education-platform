using ODC.Modules.People.Audit.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Audit.Queries.GetAuditEntry;

/// <summary>
/// One entry of the audit log.
/// </summary>
/// <param name="Trail">The trail that holds it: <c>platform</c> for the platform's own, else an organization's code.</param>
/// <param name="Id">The entry.</param>
[RequirePermission(Permissions.Audit.View)]
public sealed record GetAuditEntryQuery(string Trail, Guid Id) : IQuery<Result<AuditEntryDto>>;
