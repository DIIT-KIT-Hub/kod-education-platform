namespace ODC.Platform.Shared.Access;

/// <summary>
/// Computes the effective permissions of a user.
/// </summary>
public interface IPermissionResolver
{
    /// <summary>
    /// Returns (roles of all positions ∪ individual grants) − individual denials.
    /// Holders of the administrator role get every permission.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The effective permission codes.</returns>
    Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns the effective permissions of several people at once (two queries, whatever their number).
    /// </summary>
    /// <param name="userIds">The user identifiers.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The effective permission codes of every one of them (an empty set for a person without positions).</returns>
    Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetEffectivePermissionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}
