using ODC.Modules.Organizations.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Queries.GetOrganization;

/// <summary>
/// The request.
/// </summary>
/// <param name="Code">The code of the organization (its page is addressed by it, like the organization itself).</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record GetOrganizationQuery(string Code) : IQuery<Result<OrganizationDetailsDto>>;
