using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The e-mails about accounts: encoded names, the link to the activation, no code in the subject and the recipient's
/// language.
/// </summary>
public sealed class AccountEmailTests
{
    [Fact]
    public void Names_in_account_e_mails_are_encoded_and_the_link_leads_to_the_activation_page()
    {
        var user = new User("ivan@example.com", "<b>Петренко</b>", "<script>alert(1)</script>", null);

        var mail = AccountEmails.Invitation(user, "https://cabinet.example.com/");

        Assert.DoesNotContain("<script>", mail.Html, StringComparison.Ordinal);
        Assert.Contains("&lt;script&gt;", mail.Html, StringComparison.Ordinal);
        Assert.Contains("https://cabinet.example.com/account/activate", mail.Html, StringComparison.Ordinal);
        Assert.Contains("https://cabinet.example.com/account/activate", mail.Text, StringComparison.Ordinal);
        Assert.Equal("Ваш обліковий запис у КОД створено", mail.Subject);
        Assert.Equal("ivan@example.com", mail.To);
    }

    [Fact]
    public void The_activation_code_is_in_the_body_never_in_the_subject()
    {
        var user = new User("ivan@example.com", "Петренко", "Іван", null);

        var mail = AccountEmails.ActivationCode(user, "482913", TimeSpan.FromSeconds(570), "https://cabinet.example.com");

        Assert.DoesNotContain("482913", mail.Subject, StringComparison.Ordinal);
        Assert.Contains("482913", mail.Html, StringComparison.Ordinal);
        Assert.Contains("482913", mail.Text, StringComparison.Ordinal);
        Assert.Contains("10 хв", mail.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Account_e_mails_follow_the_recipients_language_and_restore_the_culture_of_the_request()
    {
        var user = new User("john@example.com", "Smith", "John", null);
        user.SetLanguage("en");
        var before = CultureInfo.CurrentUICulture;

        var invitation = AccountEmails.Invitation(user, "https://cabinet.example.com");
        var code = AccountEmails.ActivationCode(user, "111111", TimeSpan.FromMinutes(10), "https://cabinet.example.com");

        Assert.Equal("Your ODC account has been created", invitation.Subject);
        Assert.Equal("ODC account activation code", code.Subject);
        Assert.Equal(before, CultureInfo.CurrentUICulture);
        Assert.NotEqual(invitation.Html, AccountEmails.PasswordReset(user, "https://cabinet.example.com").Html);
    }
}
