using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.BeginMaintenanceBypass;

/// <summary>
/// Allows the bypass only during a maintenance that has begun, by what the gate of this very process knows, and writes it
/// into the platform's trail before the cookie exists.
/// </summary>
/// <param name="state">The maintenance as this process knows it.</param>
/// <param name="db">The master database.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
/// <param name="timeProvider">The clock.</param>
internal sealed class BeginMaintenanceBypassHandler(MaintenanceState state, MasterDbContext db, IAuditLogger audit, TimeProvider timeProvider) : IRequestHandler<BeginMaintenanceBypassCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> HandleAsync(BeginMaintenanceBypassCommand request, CancellationToken cancellationToken)
    {
        var snapshot = state.Snapshot;
        if (snapshot.WindowId is not { } window || snapshot.PhaseAt(timeProvider.GetUtcNow()) is not (MaintenancePhase.ReadOnly or MaintenancePhase.Full))
        {
            return Error.Conflict(Texts.T("Зараз обслуговування не триває, тому кабінет і так працює для всіх."), MaintenanceAdministration.NotActiveCode);
        }

        audit.Add(AuditActions.MaintenanceBypassStarted, nameof(MaintenanceWindow), window.ToString(), "Адміністратор працює в кабінеті під час обслуговування", AuditTrail.Platform);
        await db.SaveChangesAsync(cancellationToken);
        return window;
    }
}
