using ODC.Modules.Identity.Auth.Dtos;

namespace ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;

/// <summary>
/// A new authenticator to connect: the browser sends the token back with the first code of the application
/// (<c>PUT /api/v1/profile/authenticator</c>).
/// </summary>
/// <param name="Token">The opaque token (the server keeps nothing).</param>
/// <param name="ExpiresAt">When it stops being valid.</param>
/// <param name="Setup">The key and its QR code.</param>
public sealed record AuthenticatorDraftDto(string Token, DateTimeOffset ExpiresAt, AuthenticatorSetupResponseDto Setup);
