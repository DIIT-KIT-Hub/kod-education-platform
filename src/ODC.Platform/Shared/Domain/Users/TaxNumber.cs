using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Domain.Users;

/// <summary>
/// The registration number of a taxpayer's account card (РНОКПП): ten digits, the last a check digit. A qualified
/// certificate of a Ukrainian person carries it, so a signature is matched to the account by it rather than by the name
/// alone (review C1).
/// </summary>
public static class TaxNumber
{
    /// <summary>
    /// The number of digits.
    /// </summary>
    public const int Length = 10;

    /// <summary>
    /// The error code of a number another account holds: typed by an administrator, or confirmed by its owner's signature.
    /// </summary>
    public const string TakenCode = "tax_number_taken";

    /// <summary>
    /// The weights of the first nine digits in the check digit.
    /// </summary>
    private static readonly int[] Weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];

    /// <summary>
    /// Tells whether a value is a tax number: exactly ten ASCII digits whose last one is the check digit of the others.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is.</returns>
    public static bool IsValid(ReadOnlySpan<char> value) => HasTenDigits(value) && value[^1] - '0' == CheckDigitOf(value);

    /// <summary>
    /// Normalizes a tax number typed by an administrator: spaces around it are dropped and an empty value is none.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>The tax number, or <see langword="null"/>.</returns>
    /// <exception cref="DomainException">The value is not ten digits or its check digit is wrong.</exception>
    public static string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return null;
        }

        if (!HasTenDigits(trimmed))
        {
            throw new DomainException(Texts.T("РНОКПП має складатися з 10 цифр."));
        }

        return IsValid(trimmed) ? trimmed : throw new DomainException(Texts.T("Неправильний РНОКПП: контрольна цифра не збігається."));
    }

    /// <summary>
    /// Tells whether a value is exactly ten ASCII digits.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <returns>Whether it is.</returns>
    private static bool HasTenDigits(ReadOnlySpan<char> value) => value.Length == Length && !value.ContainsAnyExceptInRange('0', '9');

    /// <summary>
    /// The check digit of a number: the first nine digits weighted by −1, 5, 7, 9, 4, 6, 10, 5, 7, the sum modulo 11,
    /// then modulo 10.
    /// </summary>
    /// <param name="value">Ten digits.</param>
    /// <returns>The check digit.</returns>
    private static int CheckDigitOf(ReadOnlySpan<char> value)
    {
        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            sum += Weights[i] * (value[i] - '0');
        }

        return (((sum % 11) + 11) % 11) % 10;
    }
}
