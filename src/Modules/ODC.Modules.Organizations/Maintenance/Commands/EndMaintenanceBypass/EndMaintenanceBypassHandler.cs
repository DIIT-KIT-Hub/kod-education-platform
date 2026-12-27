using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Organizations.Maintenance.Commands.EndMaintenanceBypass;

/// <summary>
/// Writes the end of a bypass into the platform's trail; one that was not on leaves no entry.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="audit">The audit logger (the platform's trail).</param>
internal sealed class EndMaintenanceBypassHandler(MasterDbContext db, IAuditLogger audit) : IRequestHandler<EndMaintenanceBypassCommand, Result>
{
    /// <inheritdoc />
    public async Task<Result> HandleAsync(EndMaintenanceBypassCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.WindowId is { } window)
        {
            audit.Add(AuditActions.MaintenanceBypassEnded, nameof(MaintenanceWindow), window.ToString(), "Адміністратор завершив роботу в кабінеті під час обслуговування", AuditTrail.Platform);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }
}
