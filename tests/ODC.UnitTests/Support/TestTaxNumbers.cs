namespace ODC.UnitTests.Support;

/// <summary>
/// Made-up taxpayer numbers (РНОКПП) with a valid check digit, a new one for every test person: nobody signs without a
/// number, and an account's number is unique (bound by its first signature: <c>ix_users_confirmed_tax_number</c>). They start with 4, so they never meet the
/// numbers tests write themselves (1234567899 of <see cref="TestAuthority.Person"/>, 3000…).
/// </summary>
internal static class TestTaxNumbers
{
    /// <summary>
    /// The weights of the first nine digits in the check digit.
    /// </summary>
    private static readonly int[] Weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];

    /// <summary>
    /// The last number handed out.
    /// </summary>
    private static int _last;

    /// <summary>
    /// A number no other test person of this run has.
    /// </summary>
    /// <returns>Ten digits.</returns>
    public static string Next()
    {
        var digits = (400_000_000 + Interlocked.Increment(ref _last)).ToString("D9", System.Globalization.CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < Weights.Length; i++)
        {
            sum += Weights[i] * (digits[i] - '0');
        }

        return digits + ((((sum % 11) + 11) % 11) % 10).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
