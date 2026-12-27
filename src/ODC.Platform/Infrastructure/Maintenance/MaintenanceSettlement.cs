using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// Writes down what the clock did to the open window: that it began, and that one which ends by itself is over. The phase
/// never waits for it (it follows from the window's times); the row and the audit trail do.
/// </summary>
internal static class MaintenanceSettlement
{
    /// <summary>
    /// Settles the open window in a scope of its own as the system, whoever asks. Of two processes at it at once the
    /// version of the row lets one write.
    /// </summary>
    /// <param name="scopes">Creates the scope.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when something was written here.</returns>
    public static async Task<bool> SettleAsync(IServiceScopeFactory scopes, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var written = false;
        await OrganizationScopes.RunAsServerAsync(scopes, null, async services =>
        {
            var master = services.GetRequiredService<MasterDbContext>();
            if (await master.MaintenanceWindows.FirstOrDefaultAsync(static w => w.IsOpen, cancellationToken) is not { } window)
            {
                return;
            }

            var now = timeProvider.GetUtcNow();
            var begun = window.NoteStart(now);
            var ended = window.Settle(now);
            if (begun)
            {
                master.AuditEntries.Add(MaintenanceAudit.Entry(window, AuditActions.MaintenanceStarted, null, now));
            }

            if (ended)
            {
                master.AuditEntries.Add(MaintenanceAudit.Entry(window, AuditActions.MaintenanceEnded, null, now));
            }

            if (!begun && !ended)
            {
                return;
            }

            try
            {
                await master.SaveChangesAsync(cancellationToken);
                written = true;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Another process or an administrator was first: the next look shows what they left.
                master.DiscardChanges();
            }
        });
        return written;
    }
}
