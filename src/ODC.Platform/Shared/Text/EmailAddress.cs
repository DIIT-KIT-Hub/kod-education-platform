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
/// nothing valid is refused). The address must also be one mailbox to MimeKit, which writes the e-mails. It is the one rule
/// of every address the cabinet keeps or looks up (review R1-Z04 = R4-Z02): the accounts are found by it too
/// (<c>EmailLookupNormalizer</c>, the lookup normalizer of Identity), the settings are checked by it
/// (<c>Seed:AdminEmail</c>; <c>Email:FromAddress</c>: <see cref="NormalizeSender"/>), and the client's forms take what it
/// takes (<c>shared/lib/emailAddress.ts</c>).
/// </summary>
public static class EmailAddress
{
    /// <summary>
    /// Validates and normalizes an e-mail address: trimmed, lower case, the domain in its ASCII form.
    /// </summary>
    /// <param name="email">The raw value.</param>
    /// <returns>The normalized address or <see langword="null"/> when invalid (also a mailbox that is not ASCII, review
    /// R4-Y01: <see cref="Refusal"/> tells the person why).</returns>
    public static string? Normalize(string? email) => WithAsciiDomain(email?.Trim().ToLowerInvariant());

    /// <summary>
    /// Validates the address the cabinet sends from (<c>Email:FromAddress</c>, review R4-X06) by the same rule, keeping
    /// the mailbox as it was typed: a plain address without a name (the name belongs in <c>Email:FromName</c>), its domain
    /// in the ASCII form.
    /// </summary>
    /// <param name="address">The setting.</param>
    /// <returns>The address, or <see langword="null"/> when it is none.</returns>
    public static string? NormalizeSender(string? address) => WithAsciiDomain(address?.Trim());

    /// <summary>
    /// A word typed into a search of people: a whole address in the form the accounts keep (review R1-Z04: they keep a
    /// domain of another script in its ASCII form, so the typed one would find nobody), anything else as it was typed.
    /// </summary>
    /// <param name="word">The word.</param>
    /// <returns>What to look for.</returns>
    public static string SearchTerm(string word) => Normalize(word) ?? word;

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

    /// <summary>
    /// Validates a trimmed address and writes its domain in the ASCII form (lower case).
    /// </summary>
    /// <param name="value">The address.</param>
    /// <returns>The address, or <see langword="null"/> when it is none the cabinet keeps.</returns>
    private static string? WithAsciiDomain(string? value)
    {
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
}
