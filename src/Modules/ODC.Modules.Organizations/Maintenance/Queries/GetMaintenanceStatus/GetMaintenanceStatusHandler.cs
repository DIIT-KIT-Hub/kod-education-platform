using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;

/// <summary>
/// Answers from the memory of the process: it asks no database, so it costs nothing however many pages ask at once and
/// answers a person without an organization too. A window that is not announced yet is told to nobody here.
/// </summary>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="currentUser">The current user, if anybody is signed in.</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class GetMaintenanceStatusHandler(MaintenanceState state, ICurrentUser currentUser, TimeProvider timeProvider) : IRequestHandler<GetMaintenanceStatusQuery, Result<MaintenanceStatusDto>>
{
    /// <inheritdoc />
    public Task<Result<MaintenanceStatusDto>> HandleAsync(GetMaintenanceStatusQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var notice = MaintenanceNoticeDto.From(state.Snapshot, timeProvider.GetUtcNow(), Languages.Current == Languages.English);
        var canManage = currentUser.IsAuthenticated && currentUser.Has(Permissions.Administration.AllOrganizations);
        return Task.FromResult<Result<MaintenanceStatusDto>>(new MaintenanceStatusDto(notice.Now, notice.Phase, notice.Window, canManage, request.Bypass));
    }
}
