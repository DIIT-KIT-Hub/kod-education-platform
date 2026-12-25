using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.Modules.Integrations.Mcp.Services;

/// <summary>
/// Records in the organization's audit trail that a program called a tool (scoped): the key and the tool, never the
/// arguments. An assistant calls a tool many times in a row, so a key and a tool are named at most once in
/// <see cref="AuditInterval"/>.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class McpActivity(OrganizationDbContext db, IAuditLogger audit, TimeProvider time, ILogger<McpActivity> logger)
{
    /// <summary>
    /// How long the trail names one tool of one key only once.
    /// </summary>
    public static readonly TimeSpan AuditInterval = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How long a call waits for its record at most.
    /// </summary>
    private static readonly TimeSpan LongestRecord = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Records a call. A record that fails is logged and spoils no answer. Two calls at the same moment may both write one.
    /// </summary>
    /// <param name="key">The API key.</param>
    /// <param name="tool">The tool.</param>
    /// <returns>A task.</returns>
    public async Task RecordAsync(Guid key, string tool)
    {
        // Not the request's token: a client that leaves after asking has asked all the same.
        using var deadline = new CancellationTokenSource(LongestRecord);
        try
        {
            var id = key.ToString();
            var since = time.GetUtcNow() - AuditInterval;
            var known = await db.AuditEntries.AsNoTracking().AnyAsync(
                e => e.EntityType == nameof(ApiKey) && e.EntityId == id && e.OccurredAt > since && e.Action == AuditActions.McpCalled && e.Details == tool,
                deadline.Token);
            if (!known)
            {
                audit.Add(AuditActions.McpCalled, nameof(ApiKey), id, tool, AuditTrail.Organization);
                await db.SaveChangesAsync(deadline.Token);
            }
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException or RetryLimitExceededException or TimeoutException or InvalidOperationException or OperationCanceledException)
        {
            audit.Discard();
            db.DiscardChanges();
            LogRecordFailed(logger, key, exception);
        }
    }

    /// <summary>
    /// Logs a call whose record failed.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="key">The API key.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "A call of an MCP tool with API key {Key} was not audited")]
    private static partial void LogRecordFailed(ILogger logger, Guid key, Exception exception);
}
