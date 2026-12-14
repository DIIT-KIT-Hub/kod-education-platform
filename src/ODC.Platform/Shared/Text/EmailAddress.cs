using System.Globalization;
using System.Net.Mail;
using System.Text;
using MimeKit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Text;

/// <summary>
/// E-mail addresses used as logins. Every address the cabinet keeps is plain ASCII (review R4-Y01): the mailbox (the
/// part before <c>@</c>) only of ASCII characters — an internationalized one needs the SMTPUTF8 extension of the mail
/// server, MailKit refuses some of them before a command is sent (mixed scripts, an A-label domain) and the cabinet has
/// not been verified with such a server —, and a domain of another script in its ASCII form (IDNA: <c>пошта.укр</c> →
/// <c>xn--80a1acn3a.xn--j1amh</c>, which every mail server takes without SMTPUTF8; an <c>xn--</c> label that decodes to
/// nothing valid is refused). The address must also be one mailbox to MimeKit, which writes the e-mails.
/// </summary>
public static class EmailAddress
{
    /// <summary>
    /// Validates and normalizes an e-mail address: trimmed, lower case, the domain in its ASCII form.
    /// </summary>
    /// <param name="email">The raw value.</param>
    /// <returns>The normalized address or <see langword="null"/> when invalid (also a mailbox that is not ASCII, review
    /// R4-Y01: <see cref="Refusal"/> tells the person why).</returns>
    public static string? Normalize(string? email)
    {
        var value = email?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(value) || value.Length > User.EmailMaxLength)
        {
            return null;
        }

        var at = value.LastIndexOf('@');
        if (at <= 0 || at == value.Length - 1 || !Ascii.IsValid(value.AsSpan(0, at)))
        {
            return null;
        }

        string domain;
        try
        {
            // UTS 46 with the host name rules (letters, digits, hyphens); the ASCII form decoded again, so an xn-- label
            // that is no valid Punycode is refused like a misspelt domain.
            var idn = new IdnMapping { UseStd3AsciiRules = true };
            domain = idn.GetAscii(value[(at + 1)..]).ToLowerInvariant();
            _ = idn.GetUnicode(domain);
        }
        catch (ArgumentException)
        {
            return null;
        }

        value = string.Concat(value.AsSpan(0, at + 1), domain);
        var valid = value.Length <= User.EmailMaxLength
            && MailAddress.TryCreate(value, out var address) && address.Address == value
            && MailboxAddress.TryParse(value, out var mailbox) && mailbox.Address == value && !mailbox.IsInternational;
        return valid ? value : null;
    }

    /// <summary>
    /// Tells why <see cref="Normalize"/> refused an address, in the person's language.
    /// </summary>
    /// <param name="email">The raw value.</param>
    /// <returns>That the part before <c>@</c> must be Latin (review R4-Y01), else that the address is not valid.</returns>
    public static string Refusal(string? email)
        => HasForeignMailbox(email)
            ? Texts.T("Частина адреси електронної пошти до «@» може містити лише латинські літери, цифри й знаки: інші літери в ній поки не підтримуються.")
            : Texts.T("Вкажіть коректну адресу електронної пошти.");

    /// <summary>
    /// Tells whether the part of an address before <c>@</c> holds characters outside ASCII (which <see cref="Normalize"/>
    /// refuses, review R4-Y01).
    /// </summary>
    /// <param name="email">The raw value.</param>
    /// <returns>Whether the mailbox is not ASCII.</returns>
    public static bool HasForeignMailbox(string? email)
    {
        var value = email?.Trim() ?? string.Empty;
        var at = value.LastIndexOf('@');
        return at > 0 && !Ascii.IsValid(value.AsSpan(0, at));
    }
}
