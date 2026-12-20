namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// What the browser is asked for: a passkey to sign in with, or a new one. The browser's answer is sent back within
/// five minutes.
/// </summary>
/// <param name="Options">The WebAuthn options as JSON (<c>PublicKeyCredentialRequestOptionsJSON</c> or
/// <c>PublicKeyCredentialCreationOptionsJSON</c>).</param>
public sealed record PasskeyOptionsDto(string Options);
