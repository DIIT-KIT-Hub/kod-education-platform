namespace ODC.Modules.Identity.Auth.Activation.Dtos;

/// <summary>
/// The state of an activation.
/// </summary>
/// <param name="Stage">The stage.</param>
/// <param name="Email">The account's address at the password step (only the browser that entered the code is there); at any
/// other stage nothing but the address this very browser typed, whether or not an account has it.</param>
/// <param name="ResendAfterSeconds">Seconds until another code can be requested (0 — now).</param>
public sealed record ActivationStatus(ActivationStage Stage, string Email, int ResendAfterSeconds);
