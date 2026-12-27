using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceLimits;

/// <summary>
/// Reads the limits from the settings.
/// </summary>
/// <param name="options">The settings of the maintenance.</param>
internal sealed class GetMaintenanceLimitsHandler(IOptions<MaintenanceOptions> options) : IRequestHandler<GetMaintenanceLimitsQuery, Result<MaintenanceLimitsDto>>
{
    /// <inheritdoc />
    public Task<Result<MaintenanceLimitsDto>> HandleAsync(GetMaintenanceLimitsQuery request, CancellationToken cancellationToken)
        => Task.FromResult<Result<MaintenanceLimitsDto>>(new MaintenanceLimitsDto(options.Value.LongestWindowHours, options.Value.LongestNoticeDays));
}
