namespace ODC.Platform.Shared.Auditing;

/// <summary>
/// Writes entries to the audit trail.
/// </summary>
public interface IAuditLogger
{
    /// <summary>
    /// Adds an audit entry on behalf of the current user. The entry is saved with the next <c>SaveChangesAsync</c> of
    /// the database of its trail.
    /// </summary>
    /// <param name="action">The action code.</param>
    /// <param name="entityType">The affected entity type.</param>
    /// <param name="entityId">The affected entity identifier.</param>
    /// <param name="details">The human-readable description.</param>
    /// <param name="trail">The trail (a request that saves both databases names it).</param>
    void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either);

    /// <summary>
    /// Adds an audit entry naming an account as the one who acted, saved with the next <c>SaveChangesAsync</c> of the
    /// master database like <see cref="Add"/>: a step of a flow without a signed-in person that changes that very account
    /// (the activation, review R1-W04-1) is audited by the same save as its change.
    /// </summary>
    /// <param name="action">The action code.</param>
    /// <param name="userId">The account.</param>
    /// <param name="userName">The account's display name.</param>
    /// <param name="details">The human-readable description.</param>
    void AddFor(string action, Guid userId, string? userName, string? details = null);

    /// <summary>
    /// Writes an audit entry for an explicitly specified user and saves it immediately (used by authentication flows).
    /// </summary>
    /// <param name="action">The action code.</param>
    /// <param name="userId">The user identifier.</param>
    /// <param name="userName">The user display name.</param>
    /// <param name="details">The human-readable description.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task that completes when the entry is saved.</returns>
    Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken);
}
