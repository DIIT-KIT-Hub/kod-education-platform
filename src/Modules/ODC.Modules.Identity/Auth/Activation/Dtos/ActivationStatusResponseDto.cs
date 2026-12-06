namespace ODC.Modules.Identity.Auth.Activation.Dtos;

/// <summary>
/// The activation this browser follows.
/// </summary>
/// <param name="Stage">The stage: enter the code, choose the password, or request a new code.</param>
/// <param name="Email">The e-mail typed at the first step.</param>
/// <param name="ResendAfterSeconds">Seconds until another code can be requested (0 — now).</param>
public sealed record ActivationStatusResponseDto(ActivationStage Stage, string Email, int ResendAfterSeconds);
