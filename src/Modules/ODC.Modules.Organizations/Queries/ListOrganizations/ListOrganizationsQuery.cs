using ODC.Modules.Organizations.Dtos;
using ODC.SharedKernel;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Queries.ListOrganizations;

/// <summary>
/// The request.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListOrganizationsQuery : IQuery<Result<List<OrganizationListItemDto>>>;
