using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.SavedRoutes.Commands.DeleteSavedRoute;

/// <summary>
/// Deletes a saved route. Documents made with it keep their own routes.
/// </summary>
/// <param name="Id">The saved route.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record DeleteSavedRouteCommand(Guid Id) : ICommand<Result>;
