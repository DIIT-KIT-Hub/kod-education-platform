namespace ODC.Modules.Identity.Auth.Activation.Dtos;

/// <summary>
/// The activation a browser follows, read from its encrypted cookie.
/// </summary>
/// <param name="ChallengeId">The code request.</param>
/// <param name="Nonce">A random value of this browser's ticket: the code binds the request to the browser that entered it.</param>
/// <param name="Email">The address typed by the user (shown back to them).</param>
public sealed record ActivationFlow(Guid ChallengeId, string Nonce, string Email);
