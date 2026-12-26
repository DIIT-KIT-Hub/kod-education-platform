namespace ODC.Modules.Identity.Auth.Activation.Dtos;

/// <summary>
/// The activation this browser follows.
/// </summary>
/// <param name="Stage">The stage: enter the code, choose the password, or request a new code.</param>
/// <param name="Email">The account's e-mail at the password step; before it the e-mail this browser typed at the first
/// step, whether or not an account has it.</param>
/// <param name="ResendAfterSeconds">Seconds until another code can be requested (0 — now).</param>
public sealed record ActivationStatusResponseDto(ActivationStage Stage, string Email, int ResendAfterSeconds)
{
    /// <summary>
    /// Describes the state of an activation.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <returns>The answer.</returns>
    public static ActivationStatusResponseDto From(ActivationStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);
        return new(status.Stage, status.Email, status.ResendAfterSeconds);
    }
}
