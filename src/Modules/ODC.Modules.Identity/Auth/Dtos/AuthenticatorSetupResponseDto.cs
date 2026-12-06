namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// The key of a new authenticator.
/// </summary>
/// <param name="SharedKey">The Base32 key, for copying.</param>
/// <param name="FormattedKey">The key in groups of four, for typing.</param>
/// <param name="QrCodeSvg">The <c>otpauth://</c> URI as an SVG QR code (generated on the server, no external service).</param>
public sealed record AuthenticatorSetupResponseDto(string SharedKey, string FormattedKey, string QrCodeSvg);
