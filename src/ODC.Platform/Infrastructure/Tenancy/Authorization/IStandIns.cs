namespace ODC.Platform.Infrastructure.Tenancy.Authorization;

/// <summary>
/// Whom a person stands in for in the current organization at this moment: it widens what they see, so it is a part of
/// their rights (<see cref="RightsFingerprint"/>).
/// </summary>
public interface IStandIns
{
    /// <summary>
    /// Finds the absent people a person stands in for.
    /// </summary>
    /// <param name="userId">The person.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The absent people.</returns>
    Task<IReadOnlyCollection<Guid>> FindAsync(Guid userId, CancellationToken cancellationToken);
}
