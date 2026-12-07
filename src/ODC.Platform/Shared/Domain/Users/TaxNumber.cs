using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// The registration number of a taxpayer's account card (РНОКПП): ten digits. A qualified certificate of a Ukrainian
/// person carries it, so a signature is matched to the account by it rather than by the name alone (review C1).
/// </summary>
public static class TaxNumber
{
    /// <summary>
    /// The number of digits.
    /// </summary>
    public const int Length = 10;

    /// <summary>
    /// Tells whether a value is a tax number: exactly ten ASCII digits.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsValid(ReadOnlySpan<char> value) => value.Length == Length && !value.ContainsAnyExceptInRange('0', '9');

    /// <summary>
    /// Normalizes a tax number typed by an administrator: spaces around it are dropped and an empty value is none.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The tax number, or <see langword="null"/>.</returns>
    /// <exception cref="DomainException">The value is not ten digits.</exception>
    public static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        return IsValid(trimmed) ? trimmed : throw new DomainException(Texts.T("РНОКПП має складатися з 10 цифр."));
    }
}
