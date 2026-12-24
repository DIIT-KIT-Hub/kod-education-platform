using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Counterparties.Domain;

/// <summary>
/// The code of a legal entity in the state register (ЄДРПОУ): eight digits, the last of which checks the others.
/// </summary>
public static class EdrpouCode
{
    /// <summary>
    /// The number of digits.
    /// </summary>
    public const int Length = 8;

    /// <summary>
    /// The first of the codes counted with the other weights.
    /// </summary>
    private const int MiddleRangeStart = 30_000_000;

    /// <summary>
    /// The last of the codes counted with the other weights.
    /// </summary>
    private const int MiddleRangeEnd = 60_000_000;

    /// <summary>
    /// What is added to every weight when the first remainder is no digit.
    /// </summary>
    private const int SecondRound = 2;

    /// <summary>
    /// The weights of the first seven digits.
    /// </summary>
    private static readonly int[] Weights = [1, 2, 3, 4, 5, 6, 7];

    /// <summary>
    /// The weights of the codes from 30000000 to 60000000.
    /// </summary>
    private static readonly int[] MiddleRangeWeights = [7, 1, 2, 3, 4, 5, 6];

    /// <summary>
    /// Whether a text is a code: eight digits with a right check digit.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> for a code.</returns>
    public static bool IsValid(ReadOnlySpan<char> value) => HasEightDigits(value) && value[^1] - '0' == CheckDigitOf(value);

    /// <summary>
    /// Checks a typed code.
    /// </summary>
    /// <param name="value">The typed text.</param>
    /// <returns>The code.</returns>
    /// <exception cref="DomainException">It is no code.</exception>
    public static string Read(string? value)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new DomainException(Texts.T("Вкажіть код ЄДРПОУ."));
        }

        if (!HasEightDigits(trimmed))
        {
            throw new DomainException(Texts.T("Код ЄДРПОУ має складатися з 8 цифр."));
        }

        return IsValid(trimmed) ? trimmed : throw new DomainException(Texts.T("Неправильний код ЄДРПОУ: контрольна цифра не збігається."));
    }

    /// <summary>
    /// Whether a text is exactly eight ASCII digits.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool HasEightDigits(ReadOnlySpan<char> value) => value.Length == Length && !value.ContainsAnyExceptInRange('0', '9');

    /// <summary>
    /// The check digit of a code: the weighted sum of the first seven digits modulo 11; when that is 10, the sum with
    /// every weight greater by two; when that is 10 again, zero.
    /// </summary>
    /// <param name="value">Eight digits.</param>
    /// <returns>The digit.</returns>
    private static int CheckDigitOf(ReadOnlySpan<char> value)
    {
        var number = 0;
        foreach (var digit in value)
        {
            number = (number * 10) + (digit - '0');
        }

        var weights = number is >= MiddleRangeStart and <= MiddleRangeEnd ? MiddleRangeWeights : Weights;
        var remainder = RemainderOf(value, weights, 0);
        return remainder < 10 ? remainder : RemainderOf(value, weights, SecondRound) % 10;
    }

    /// <summary>
    /// The weighted sum of the first seven digits modulo 11.
    /// </summary>
    /// <param name="value">Eight digits.</param>
    /// <param name="weights">The weights.</param>
    /// <param name="added">What is added to every weight.</param>
    /// <returns>The remainder, 0 to 10.</returns>
    private static int RemainderOf(ReadOnlySpan<char> value, int[] weights, int added)
    {
        var sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            sum += (weights[i] + added) * (value[i] - '0');
        }

        return sum % 11;
    }
}
