using Microsoft.EntityFrameworkCore;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Integrations.ApiKeys.Services;

/// <summary>
/// Ends an API key once, whoever asks at the same moment, with its entry in the platform's trail.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
internal sealed class ApiKeyEnding(MasterDbContext db, OrganizationRegistry registry, IAuditLogger audit, TimeProvider time)
{
    /// <summary>
    /// Ends a key.
    /// </summary>
    /// <param name="id">The key.</param>
    /// <param name="reason">Why.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="false"/> when it was ended before or is gone.</returns>
    public Task<bool> EndAsync(Guid id, ApiKeyEnd reason, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // The transaction may run again after a broken connection: nothing of the attempt before it stays.
                audit.Discard();
                db.DiscardChanges();

                // The row's lock decides between two requests, and leaves the marks of the key's use alone.
                var key = await db.ApiKeys.FromSql($"SELECT * FROM api_keys WHERE id = {id} AND ended_at IS NULL FOR UPDATE").AsTracking().FirstOrDefaultAsync(ct);
                if (key is null || !key.End(reason, time.GetUtcNow()))
                {
                    return false;
                }

                var organization = await registry.FindAsync(key.OrganizationId, ct);
                var revoked = reason is ApiKeyEnd.Revoked or ApiKeyEnd.RevokedByAdministrator;
                audit.Add(
                    revoked ? AuditActions.ApiKeyRevoked : AuditActions.ApiKeyExpired,
                    nameof(ApiKey),
                    key.Id.ToString(),
                    $"Ключ API «{key.Name}» ({ApiKeyToken.ShowBeginning(key.Id)}…), організація {organization?.Code}: {Explain(reason)}",
                    AuditTrail.Platform);
                await db.SaveChangesAsync(ct);
                return true;
            },
            cancellationToken);

    /// <summary>
    /// Tells why a key ended (the audit trail is kept in Ukrainian).
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The text.</returns>
    private static string Explain(ApiKeyEnd reason) => reason switch
    {
        ApiKeyEnd.Revoked => "відкликав власник",
        ApiKeyEnd.RevokedByAdministrator => "відкликав адміністратор",
        ApiKeyEnd.Expired => "закінчився строк дії",
        _ => "змінилася безпека облікового запису",
    };
}
