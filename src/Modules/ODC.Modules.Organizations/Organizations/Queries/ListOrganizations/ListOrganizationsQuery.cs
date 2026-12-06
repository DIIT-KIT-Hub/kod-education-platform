using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Organizations.Organizations.Queries.ListOrganizations;

/// <summary>
/// The request.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListOrganizationsQuery : IQuery<Result<List<OrganizationListItemDto>>>;
