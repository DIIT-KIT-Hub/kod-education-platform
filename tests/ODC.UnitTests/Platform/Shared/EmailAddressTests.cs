using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Text;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The normalization of e-mail addresses (the sign-in names).
/// </summary>
public sealed class EmailAddressTests
{
    [Theory]
    [InlineData(" Ivan.Petrenko@Example.COM ", "ivan.petrenko@example.com")]
    [InlineData("o'brien+tag@sub.example.ua", "o'brien+tag@sub.example.ua")]
    public void An_e_mail_address_is_trimmed_and_lower_cased(string value, string expected)
    {
        Assert.Equal(expected, EmailAddress.Normalize(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not an address")]
    [InlineData("Ivan <ivan@example.com>")]
    [InlineData("ivan@example.com, olena@example.com")]
    [InlineData("ivan@")]
    [InlineData("@example.com")]
    public void Anything_but_a_single_plain_address_is_refused(string? value)
    {
        Assert.Null(EmailAddress.Normalize(value));
    }

    [Fact]
    public void An_address_longer_than_the_column_is_refused()
    {
        Assert.Null(EmailAddress.Normalize(new string('a', User.EmailMaxLength) + "@example.com"));
    }
}
