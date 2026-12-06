namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// Recovery codes, shown once.
/// </summary>
/// <param name="Codes">The codes.</param>
public sealed record RecoveryCodesResponseDto(IReadOnlyList<string> Codes);
