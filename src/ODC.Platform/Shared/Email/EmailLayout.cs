using System.Globalization;
using System.Net;
using System.Text;
using ODC.SharedKernel.Localization;

namespace ODC.Platform.Shared.Email;

/// <summary>
/// Renders e-mails in the cabinet's monochrome style (white card on light grey, black mark and pill button, Manrope with
/// system fallbacks). Mail programs ignore style sheets, so every style is inline and the layout uses tables.
/// </summary>
public static class EmailLayout
{
    /// <summary>
    /// The page of the cabinet that tells a real letter from a forged one: every letter links to it.
    /// </summary>
    public const string AboutPath = "/about-emails";

    /// <summary>
    /// What stands for the address of <see cref="AboutPath"/> in a rendered letter: <see cref="WithSite"/>, called as a
    /// letter is queued, puts the cabinet's own address in its place, so that no composer of a letter can forget it.
    /// </summary>
    internal const string AboutPlaceholder = "https://site.invalid" + AboutPath;

    /// <summary>
    /// The longest code shown in large spaced digits; a longer one takes a smaller type to stay on two lines.
    /// </summary>
    private const int LongestLargeCode = 14;

    /// <summary>
    /// The font stack: Manrope where it is installed, then the system sans-serif fonts.
    /// </summary>
    private const string Font = "Manrope,'Segoe UI',Roboto,Helvetica,Arial,sans-serif";

    /// <summary>
    /// Builds the e-mail to a person.
    /// </summary>
    /// <param name="to">The address.</param>
    /// <param name="toName">The name of the recipient.</param>
    /// <param name="priority">Which e-mails go first when many wait.</param>
    /// <param name="content">The content.</param>
    /// <returns>The e-mail with its HTML and plain text bodies.</returns>
    public static EmailMessage Render(string to, string toName, EmailPriority priority, EmailContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new EmailMessage(to, toName, content.Subject, Html(content), Text(content), priority);
    }

    /// <summary>
    /// Puts the address of this cabinet into the link every letter ends with.
    /// </summary>
    /// <param name="message">The letter.</param>
    /// <param name="siteUrl">The address of the cabinet.</param>
    /// <returns>The letter to queue.</returns>
    public static EmailMessage WithSite(EmailMessage message, string siteUrl)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(siteUrl);
        var address = siteUrl.TrimEnd('/') + AboutPath;
        return message with
        {
            Html = message.Html.Replace(AboutPlaceholder, E(address), StringComparison.Ordinal),
            Text = message.Text.Replace(AboutPlaceholder, address, StringComparison.Ordinal),
        };
    }

    /// <summary>
    /// Runs a composition in a language: the texts and the formats of dates follow the recipient, not the request.
    /// </summary>
    /// <typeparam name="T">The result.</typeparam>
    /// <param name="language">The language of the recipient (<see cref="Languages"/>), or <see langword="null"/> for Ukrainian.</param>
    /// <param name="compose">Composes the e-mail.</param>
    /// <returns>The result of <paramref name="compose"/>.</returns>
    public static T InLanguage<T>(string? language, Func<T> compose)
    {
        ArgumentNullException.ThrowIfNull(compose);
        var (culture, uiCulture) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        var target = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.Normalize(language) ?? Languages.Ukrainian));
        CultureInfo.CurrentCulture = target;
        CultureInfo.CurrentUICulture = target;
        try
        {
            return compose();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = uiCulture;
        }
    }

    /// <summary>
    /// Renders the HTML body.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The HTML.</returns>
    private static string Html(EmailContent content)
    {
        var html = new StringBuilder();
        html.Append(CultureInfo.InvariantCulture, $"""
            <!DOCTYPE html>
            <html lang="{Languages.Current}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="light">
            <title>{E(content.Subject)}</title>
            </head>
            <body style="margin:0;padding:0;background:#f5f5f5;">
            <div style="display:none;max-height:0;overflow:hidden;">{E(content.Intro)}</div>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f5f5f5;font-family:{Font};color:#000000;">
            <tr><td align="center" style="padding:32px 16px;">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;">
            <tr><td style="padding:0 8px 20px;">
            <table role="presentation" cellpadding="0" cellspacing="0"><tr>
            <td width="40" height="40" align="center" valign="middle" style="width:40px;height:40px;background:#000000;border-radius:12px;color:#ffffff;font-size:20px;font-weight:800;line-height:40px;">{E(Texts.In("brand", "К"))}</td>
            <td style="padding-left:12px;">
            <div style="font-size:18px;font-weight:800;letter-spacing:0.04em;line-height:1.2;">{E(Texts.T("КОД"))}</div>
            <div style="font-size:12px;font-weight:600;color:#555555;line-height:1.4;">{E(Texts.T("Кабінет організаційних документів"))}</div>
            </td>
            </tr></table>
            </td></tr>
            <tr><td style="background:#ffffff;border:1px solid #e2e2e2;border-radius:24px;padding:32px;">
            <span style="display:inline-block;padding:4px 12px;border:1px solid #000000;border-radius:999px;font-size:12px;font-weight:700;">{E(content.Badge)}</span>
            <h1 style="margin:16px 0 8px;font-size:24px;line-height:1.25;font-weight:800;">{E(content.Title)}</h1>
            <p style="margin:0 0 24px;font-size:15px;line-height:1.6;color:#555555;">{E(content.Intro)}</p>
            {CodeBlock(content.Code)}
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:14px;">
            """);
        foreach (var (name, value) in content.Details)
        {
            html.Append(CultureInfo.InvariantCulture, $"""
                <tr><td width="38%" style="padding:10px 12px 10px 0;border-top:1px solid #ededed;color:#757575;vertical-align:top;">{E(name)}</td><td style="padding:10px 0;border-top:1px solid #ededed;font-weight:600;vertical-align:top;">{E(value)}</td></tr>
                """);
        }

        html.Append("</table>");
        foreach (var section in content.Sections ?? [])
        {
            AppendSection(html, section);
        }

        if (!string.IsNullOrWhiteSpace(content.Quote))
        {
            html.Append(CultureInfo.InvariantCulture, $"""
                <div style="margin-top:24px;padding:16px 20px;background:#f5f5f5;border-radius:16px;font-size:14px;line-height:1.6;white-space:pre-line;">{E(content.Quote)}</div>
                """);
        }

        if (content is { ButtonText: { } label, ButtonUrl: { } url })
        {
            html.Append(CultureInfo.InvariantCulture, $"""
                <table role="presentation" cellpadding="0" cellspacing="0" style="margin-top:28px;"><tr>
                <td style="background:#000000;border-radius:999px;"><a href="{E(url)}" style="display:inline-block;padding:14px 28px;font-size:15px;font-weight:700;color:#ffffff;text-decoration:none;">{E(label)}</a></td>
                </tr></table>
                """);
        }

        html.Append(CultureInfo.InvariantCulture, $"""
            </td></tr>
            <tr><td style="padding:20px 8px 0;font-size:12px;line-height:1.6;color:#757575;">{E(content.Footer)}{FooterLinks([.. content.FooterLinks ?? [], AboutLink()])}</td></tr>
            </table>
            </td></tr>
            </table>
            </body>
            </html>
            """);
        return html.ToString();
    }

    /// <summary>
    /// Renders a list of links under a heading.
    /// </summary>
    /// <param name="html">The body.</param>
    /// <param name="section">The list.</param>
    private static void AppendSection(StringBuilder html, EmailSection section)
    {
        html.Append(CultureInfo.InvariantCulture, $"""
            <h2 style="margin:24px 0 4px;font-size:16px;line-height:1.35;font-weight:800;">{E(section.Title)}</h2>
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:14px;">
            """);
        foreach (var link in section.Links)
        {
            html.Append(CultureInfo.InvariantCulture, $"""
                <tr><td style="padding:10px 0;border-top:1px solid #ededed;line-height:1.5;"><a href="{E(link.Url)}" style="color:#000000;font-weight:600;text-decoration:underline;">{E(link.Text)}</a>{NoteOf(link)}</td></tr>
                """);
        }

        html.Append("</table>");
    }

    /// <summary>
    /// Renders the remark under a link.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The HTML, or an empty string.</returns>
    private static string NoteOf(EmailLink link)
        => string.IsNullOrEmpty(link.Note) ? string.Empty : $"""<div style="font-size:12px;color:#757575;">{E(link.Note)}</div>""";

    /// <summary>
    /// The link to the page about the cabinet's letters.
    /// </summary>
    /// <returns>The link.</returns>
    private static EmailLink AboutLink() => new(Texts.T("Як відрізнити лист кабінету від підробки"), AboutPlaceholder);

    /// <summary>
    /// Renders the links under the footer, a line each.
    /// </summary>
    /// <param name="links">The links.</param>
    /// <returns>The HTML.</returns>
    private static string FooterLinks(IReadOnlyList<EmailLink> links)
        => string.Concat(links.Select(static link => $"""<br><a href="{E(link.Url)}" style="color:#555555;text-decoration:underline;">{E(link.Text)}</a>"""));

    /// <summary>
    /// Renders the one-time code in a grey box: large digits, spaced so they read and copy easily, and a long code smaller.
    /// </summary>
    /// <param name="code">The code, or <see langword="null"/>.</param>
    /// <returns>The HTML, or an empty string.</returns>
    private static string CodeBlock(string? code)
    {
        if (string.IsNullOrEmpty(code))
        {
            return string.Empty;
        }

        var type = code.Length > LongestLargeCode ? "font-size:18px;line-height:1.6;letter-spacing:0.06em" : "font-size:34px;letter-spacing:0.3em";
        return $"""<div style="margin:0 0 8px;padding:20px;background:#f5f5f5;border-radius:16px;text-align:center;{type};font-weight:800;font-family:Consolas,Menlo,monospace;">{E(code)}</div>""";
    }

    /// <summary>
    /// Renders the plain text body.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The text.</returns>
    private static string Text(EmailContent content)
    {
        var text = new StringBuilder();
        text.AppendLine(content.Title).AppendLine().AppendLine(content.Intro).AppendLine();
        if (!string.IsNullOrEmpty(content.Code))
        {
            text.AppendLine(content.Code).AppendLine();
        }

        foreach (var (label, value) in content.Details)
        {
            text.Append(label).Append(": ").AppendLine(value);
        }

        foreach (var section in content.Sections ?? [])
        {
            text.AppendLine().AppendLine(section.Title);
            foreach (var link in section.Links)
            {
                text.Append("- ").Append(link.Text);
                if (!string.IsNullOrEmpty(link.Note))
                {
                    text.Append(" (").Append(link.Note).Append(')');
                }

                text.AppendLine().Append("  ").AppendLine(link.Url);
            }
        }

        if (!string.IsNullOrWhiteSpace(content.Quote))
        {
            text.AppendLine().AppendLine(content.Quote);
        }

        if (content is { ButtonText: { } button, ButtonUrl: { } url })
        {
            text.AppendLine().Append(button).Append(": ").AppendLine(url);
        }

        text.AppendLine().AppendLine("—").Append(content.Footer);
        foreach (var link in (content.FooterLinks ?? []).Append(AboutLink()))
        {
            text.AppendLine().Append(link.Text).Append(": ").Append(link.Url);
        }

        return text.ToString();
    }

    /// <summary>
    /// Encodes a text for HTML.
    /// </summary>
    /// <param name="value">The text.</param>
    /// <returns>The encoded text.</returns>
    private static string E(string value) => WebUtility.HtmlEncode(value);
}
