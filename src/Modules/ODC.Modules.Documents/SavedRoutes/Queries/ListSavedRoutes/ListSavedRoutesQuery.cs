using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;

/// <summary>
/// The saved routes the current user may use: their personal ones, then the shared ones of the organization.
/// </summary>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ListSavedRoutesQuery : IQuery<IReadOnlyList<SavedRouteDto>>;
