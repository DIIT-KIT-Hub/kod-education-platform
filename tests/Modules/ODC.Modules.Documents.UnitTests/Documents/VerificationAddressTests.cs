using ODC.Modules.Documents.Documents.Verification.Services;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The end of a public address: what is printed is read again, however it was typed, and nothing else is.
/// </summary>
public sealed class VerificationAddressTests
{
    /// <summary>
    /// A code of 32 symbols.
    /// </summary>
    private const string Code = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";

    [Theory]
    [InlineData("ORG")]
    [InlineData("A-B_C")]
    [InlineData("ORG-0123")]
    public void A_written_address_is_read_back(string organization)
    {
        var address = new VerificationAddress(organization, Code);

        Assert.Equal($"{organization}-0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ", address.ToString());
        Assert.Equal(address, VerificationAddress.Read(address.ToString()));
    }

    [Theory]
    [InlineData("org-0123456789abcdefghjkmnpqrstvwxyz")]
    [InlineData(" org-O123 4567 89ab cdef ghjk mnpq rstv wxyz ")]
    [InlineData("org-0I23-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ")]
    [InlineData("org-0l23-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ")]
    public void The_case_the_spaces_and_the_letters_like_digits_do_not_matter(string text)
        => Assert.Equal(new VerificationAddress("org", Code), VerificationAddress.Read(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("ORG")]
    [InlineData("ORG-0123")]
    [InlineData("0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ")]
    [InlineData("-0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ")]
    [InlineData("ORG-U123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ")]
    [InlineData("ORG-0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXY!")]
    public void A_text_that_is_no_address_is_not_read(string? text)
        => Assert.Null(VerificationAddress.Read(text));

    [Fact]
    public void A_text_longer_than_any_address_is_not_read()
        => Assert.Null(VerificationAddress.Read(new string('A', VerificationAddress.MaxLength) + "-" + Code));

    [Fact]
    public void Every_new_code_is_another_one_of_the_alphabet()
    {
        var codes = Enumerable.Range(0, 100).Select(static _ => VerificationCodes.Create()).ToHashSet(StringComparer.Ordinal);

        Assert.Equal(100, codes.Count);
        Assert.All(codes, static code => Assert.Equal(VerificationAddress.CodeLength, code.Length));
        Assert.All(codes, static code => Assert.All(code, static symbol => Assert.Contains(symbol, VerificationAddress.Alphabet)));
    }

    [Fact]
    public void The_hash_of_nothing_is_the_hash_of_no_code()
    {
        var hash = VerificationCodes.HashOf(Code);

        Assert.Equal(VerificationCodes.HashOfNothing.Length, hash.Length);
        Assert.DoesNotContain('X', hash);
    }
}
