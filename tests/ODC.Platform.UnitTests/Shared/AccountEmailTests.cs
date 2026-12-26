using System.Globalization;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.Platform.UnitTests.Shared;

/// <summary>
/// The e-mails about accounts: encoded names, the link to the activation, no code in the subject, the recipient's
/// language, and no name sent to an address nobody proved (review R1-X01).
/// </summary>
public sealed class AccountEmailTests
{
    [Fact]
    public void Names_in_account_e_mails_are_encoded_and_the_link_leads_to_the_activation_page()
    {
        var user = new User("ivan@example.com", "<b>Петренко</b>", "<script>alert(1)</script>", null) { EmailConfirmed = true };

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

    [Fact]
    public void An_address_nobody_proved_gets_e_mails_that_name_nobody()
    {
        // Review R1-X01: an address an administrator typed or the owner changed may be a stranger's; until the owner proves
        // it, the account's e-mails carry no name — neither in the greeting nor in the recipient's header.
        var user = new User("new.address@example.com", "Петренко", "Іванна", "Олегівна");
        var site = "https://cabinet.example.com";
        var mails = new[]
        {
            AccountEmails.Invitation(user, site),
            AccountEmails.PasswordReset(user, site),
            AccountEmails.AuthenticatorReset(user, site),
            AccountEmails.ActivationCode(user, "123456", TimeSpan.FromMinutes(10), site),
            AccountEmails.SecondFactorLockout(user, 5, DateTimeOffset.UtcNow.AddMinutes(15), site),
            AccountEmails.EmailConfirmationCode(user, "654321", TimeSpan.FromMinutes(10), site),
        };

        Assert.All(mails, static mail =>
        {
            Assert.Equal("new.address@example.com", mail.To);
            Assert.Equal(string.Empty, mail.ToName);
            Assert.DoesNotContain("Петренко", mail.Html, StringComparison.Ordinal);
            Assert.DoesNotContain("Іванна", mail.Html, StringComparison.Ordinal);
            Assert.DoesNotContain("Петренко", mail.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("Іванна", mail.Text, StringComparison.Ordinal);
        });
        Assert.Contains("Вітаємо!", mails[0].Text, StringComparison.Ordinal);

        // Proved: the owner is named again; the code for a changed address never names anyone.
        user.EmailConfirmed = true;
        Assert.Equal(user.FullName, AccountEmails.Invitation(user, site).ToName);
        Assert.Contains("Вітаємо, Іванна!", AccountEmails.Invitation(user, site).Text, StringComparison.Ordinal);
        Assert.Equal(user.FullName, AccountEmails.SecondFactorLockout(user, 5, DateTimeOffset.UtcNow.AddMinutes(15), site).ToName);
        var code = AccountEmails.EmailConfirmationCode(user, "654321", TimeSpan.FromMinutes(10), site);
        Assert.Equal(string.Empty, code.ToName);
        Assert.DoesNotContain("654321", code.Subject, StringComparison.Ordinal);
        Assert.Contains("654321", code.Text, StringComparison.Ordinal);
        Assert.Contains("https://cabinet.example.com/profile", code.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void A_blocked_account_is_told_of_a_reset_without_a_call_to_sign_in_or_activate()
    {
        // Review R1-X02: the notice asked a blocked owner to activate the account, whose activation then sent no code.
        const string site = "https://cabinet.example.com";
        var user = new User("owner@example.com", "Петренко", "Іван", null) { EmailConfirmed = true };
        var password = AccountEmails.PasswordReset(user, site);
        var authenticator = AccountEmails.AuthenticatorReset(user, site);
        Assert.Contains("https://cabinet.example.com/account/activate", password.Text, StringComparison.Ordinal);
        Assert.Contains("підключіть автентифікатор знову", authenticator.Text, StringComparison.Ordinal);
        Assert.Contains("href=\"https://cabinet.example.com/\"", authenticator.Html, StringComparison.Ordinal);

        user.SetActive(false);
        foreach (var mail in new[] { AccountEmails.PasswordReset(user, site), AccountEmails.AuthenticatorReset(user, site) })
        {
            Assert.Contains("Обліковий запис зараз заблоковано, увійти не можна.", mail.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("cabinet.example.com", mail.Text, StringComparison.Ordinal);

            // The only link left is the one every e-mail of the cabinet ends with: what these e-mails are.
            Assert.DoesNotContain("href=", mail.Html.Replace($"href=\"{EmailLayout.AboutPlaceholder}\"", string.Empty, StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.DoesNotContain("активацію", mail.Text, StringComparison.Ordinal);
            Assert.DoesNotContain("підключіть", mail.Text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void A_changed_address_is_unproven_and_a_changed_case_is_not()
    {
        // Review R1-X01: changing the address left it confirmed, so the account's e-mails named the person to whoever
        // received them there.
        var user = new User("owner@example.com", "Петренко", "Іван", null) { EmailConfirmed = true };

        Assert.False(user.ChangeEmail("owner@example.com"));
        Assert.True(user.EmailConfirmed);
        Assert.False(user.ChangeEmail("OWNER@example.com".ToLowerInvariant()));
        Assert.True(user.EmailConfirmed);

        Assert.True(user.ChangeEmail("moved@example.com"));
        Assert.False(user.EmailConfirmed);
        Assert.Equal(("moved@example.com", "moved@example.com"), (user.Email, user.UserName));
    }
}
