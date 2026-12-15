using Microsoft.AspNetCore.Identity;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Identity.Accounts;

/// <summary>
/// The normalization by which Identity finds an account (review R1-Z04 = R4-Z02): the cabinet's rule of addresses
/// (<see cref="EmailAddress.Normalize"/>) first, then Identity's own (NFC and upper case). The accounts keep the domain of
/// an address in its ASCII form, so a person typing it as they know it (<c>ivan@пошта.укр</c>) signs in, and every key made
/// of a typed address — the sign-in throttle, the guards of new devices, the activation requests — is the same for both
/// spellings. An address the rule refuses (a mailbox outside ASCII of an account made before the rule) is normalized as
/// Identity does, so its owner still signs in by its own spelling.
/// </summary>
public sealed class EmailLookupNormalizer : ILookupNormalizer
{
    /// <summary>
    /// Identity's own normalization.
    /// </summary>
    private static readonly UpperInvariantLookupNormalizer Standard = new();

    /// <inheritdoc />
    /// <remarks>The user name of every account is its address.</remarks>
    public string? NormalizeName(string? name) => Standard.NormalizeName(EmailAddress.Normalize(name) ?? name);

    /// <inheritdoc />
    public string? NormalizeEmail(string? email) => Standard.NormalizeEmail(EmailAddress.Normalize(email) ?? email);
}
