namespace ODC.Platform.Shared.Identity;

/// <summary>
/// Tells whether the person of the request confirmed with a second factor lately that it is them (step-up authentication,
/// audit AUTH-01). The pipeline asks it for the requests marked <c>[RequiresStepUp]</c>.
/// </summary>
public interface IStepUp
{
    /// <summary>
    /// Whether the sign-in of the request was confirmed lately enough.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> while the last confirmation is in force; <see langword="false"/> without a sign-in.</returns>
    Task<bool> IsConfirmedAsync(CancellationToken cancellationToken);
}
