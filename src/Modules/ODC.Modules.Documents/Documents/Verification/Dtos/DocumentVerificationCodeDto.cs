namespace ODC.Modules.Documents.Documents.Verification.Dtos;

/// <summary>
/// The public verification code of a document and what the current user may do with it.
/// </summary>
/// <param name="Code">The code in groups, or <see langword="null"/> while there is none (or it cannot be read).</param>
/// <param name="Address">The public address its QR code holds.</param>
/// <param name="CreatedAt">The moment it was created.</param>
/// <param name="IsUnreadable">Whether there is a code the server can no longer decrypt: it is to be revoked and made
/// anew.</param>
/// <param name="CanCreate">Whether the user may create the code.</param>
/// <param name="CanRevoke">Whether the user may revoke it.</param>
public sealed record DocumentVerificationCodeDto(
    string? Code,
    string? Address,
    DateTimeOffset? CreatedAt,
    bool IsUnreadable,
    bool CanCreate,
    bool CanRevoke);
