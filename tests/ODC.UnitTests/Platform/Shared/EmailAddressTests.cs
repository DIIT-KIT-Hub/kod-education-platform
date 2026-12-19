using System.Globalization;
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

        // The ASCII form of a domain counts: a short Cyrillic domain may grow past the column.
        Assert.Null(EmailAddress.Normalize(new string('a', User.EmailMaxLength - 20) + "@" + new string('ї', 15) + ".укр"));
    }

    [Theory]
    [InlineData("ivan@пошта.укр", "ivan@xn--80a1acn3a.xn--j1amh")]
    [InlineData(" Ivan@ПОШТА.укр ", "ivan@xn--80a1acn3a.xn--j1amh")]
    [InlineData("ivan@xn--80a1acn3a.xn--j1amh", "ivan@xn--80a1acn3a.xn--j1amh")]
    public void A_domain_of_another_script_is_kept_in_its_ascii_form(string value, string expected)
    {
        // Review R4-Y01: every kept address is ASCII, so no e-mail needs SMTPUTF8; both spellings find one account.
        Assert.Equal(expected, EmailAddress.Normalize(value));
    }

    [Theory]
    [InlineData("ivan@1234", "ivan@1234")]
    [InlineData("ivan@0x7f", "ivan@0x7f")]
    [InlineData("ivan@１２３４", "ivan@1234")]
    [InlineData("ivan@example.123", "ivan@example.123")]
    [InlineData("ivan@1.2.3.4", "ivan@1.2.3.4")]
    [InlineData("ivan@999.1.1.1", "ivan@999.1.1.1")]
    [InlineData("ivan@example.0x1f", "ivan@example.0x1f")]
    [InlineData("ivan@123.com", "ivan@123.com")]
    [InlineData("ivan@example.com.", null)]
    [InlineData("ivan@1234.", null)]
    public void A_domain_of_digits_is_kept_as_it_is_typed(string value, string? expected)
    {
        // Review R6-A05: never read as an IPv4 address; the client's emailAddress.test.ts holds the forms to the same answers.
        Assert.Equal(expected, EmailAddress.Normalize(value));
    }

    [Theory]
    [InlineData("й@example.com")]
    [InlineData("éі@example.com")]
    [InlineData("і@xn--80a.com")]
    [InlineData("іван@пошта.укр")]
    public void A_mailbox_outside_ascii_is_refused_with_its_own_reason(string value)
    {
        // Review R4-Y01: MailKit refuses some of them before sending (mixed scripts, an A-label domain) and the others
        // need SMTPUTF8, which the cabinet has not been verified with.
        Assert.Null(EmailAddress.Normalize(value));
        Assert.True(EmailAddress.HasForeignMailbox(value));
        Assert.Equal("Частина адреси електронної пошти до «@» може містити лише латинські літери, цифри й знаки: інші літери в ній поки не підтримуються.", EmailAddress.Refusal(value));
    }

    [Theory]
    [InlineData("ivan@xn--zz.com")]
    [InlineData("ivan@exa_mple.com")]
    [InlineData("ivan@-example.com")]
    [InlineData("ivan@example..com")]
    public void A_domain_that_is_no_host_name_is_refused(string value)
    {
        Assert.Null(EmailAddress.Normalize(value));
        Assert.False(EmailAddress.HasForeignMailbox(value));
        Assert.Equal("Вкажіть коректну адресу електронної пошти.", EmailAddress.Refusal(value));
    }

    [Theory]
    [InlineData("ivan@пошта.укр", "ivan@xn--80a1acn3a.xn--j1amh")]
    [InlineData("Петренко", "Петренко")]
    [InlineData("пошта.укр", "пошта.укр")]
    [InlineData("й@example.com", "й@example.com")]
    public void A_search_by_a_whole_address_looks_for_the_form_the_accounts_keep(string word, string expected)
    {
        // Review R1-Z04: the accounts keep the domain in ASCII, so the address as people write it found nobody.
        Assert.Equal(expected, EmailAddress.SearchTerm(word));
    }

    [Fact]
    public void The_reasons_are_translated()
    {
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("The part of an email address before “@” may contain only Latin letters, digits and symbols: other letters there are not supported yet.", EmailAddress.Refusal("й@example.com"));
            Assert.Equal("Enter a valid email address.", EmailAddress.Refusal("ivan@"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = culture;
        }
    }
}
