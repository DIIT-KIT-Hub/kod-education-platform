using System.Net;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Ganss.Xss;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Media;

namespace ODC.Platform.Infrastructure.Text;

/// <summary>
/// An allow-list sanitizer (HtmlSanitizer) for the markup of the news editor. Images must be uploaded images
/// (<c>/media/{id}</c>), links may use http(s), mailto and tel, external links open in a new tab without a referrer,
/// and only text alignment and table column widths survive in <c>style</c>.
/// </summary>
internal sealed partial class RichTextSanitizer : IRichTextSanitizer
{
    /// <summary>
    /// The host relative links are resolved against to tell whether they stay in the cabinet; it exists nowhere.
    /// </summary>
    private const string OwnHost = "cabinet.invalid";

    /// <summary>
    /// The configured sanitizer (thread-safe once configured).
    /// </summary>
    private readonly HtmlSanitizer _sanitizer;

    /// <summary>
    /// The sanitizer of chat messages (text formatting only; the chat editor produces nothing else).
    /// </summary>
    private readonly HtmlSanitizer _messageSanitizer;

    /// <summary>
    /// The sanitizer of the texts of documents (exactly what their PDF can show). The text of a removed element stays.
    /// </summary>
    private readonly HtmlSanitizer _documentSanitizer;

    /// <summary>
    /// Initializes a new instance of the <see cref="RichTextSanitizer"/> class.
    /// </summary>
    public RichTextSanitizer()
    {
        _sanitizer = new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "p", "br", "h2", "h3", "h4", "strong", "b", "em", "i", "u", "s", "del", "code", "pre", "blockquote",
                "ul", "ol", "li", "hr", "a", "img", "div", "table", "thead", "tbody", "tr", "th", "td", "colgroup", "col",
            },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "href", "target", "rel", "title", "src", "alt", "width", "height", "loading", "decoding",
                "data-type", "data-full", "colspan", "rowspan", "colwidth", "start", "style",
            },
            AllowedCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "text-align", "width", "min-width" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "tel" },
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href", "src", "data-full" },
        });
        _sanitizer.PostProcessNode += static (_, args) =>
        {
            if (args.Node is IElement element)
            {
                Normalize(element);
            }
        };

        _messageSanitizer = new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "p", "br", "strong", "b", "em", "i", "u", "s", "code", "pre", "blockquote", "ul", "ol", "li", "a",
            },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href", "target", "rel", "start" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "http", "https", "mailto", "tel" },
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "href" },
        });
        _messageSanitizer.PostProcessNode += static (_, args) =>
        {
            if (args.Node is IElement element)
            {
                Normalize(element);
            }
        };

        _documentSanitizer = new HtmlSanitizer(new HtmlSanitizerOptions
        {
            AllowedTags = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "p", "br", "h1", "h2", "h3", "strong", "b", "em", "i", "u", "ul", "ol", "li",
                "table", "thead", "tbody", "tr", "th", "td",
            },
            AllowedAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "colspan", "start", "style" },
            AllowedCssProperties = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "text-align" },
            AllowedSchemes = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            UriAttributes = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
        });
        _documentSanitizer.RemovingTag += static (_, args) =>
        {
            // A link or a coloured word pasted from elsewhere loses its element, never its words; a script or a style goes whole.
            if (args.Tag.LocalName is "a" or "span" or "font" or "s" or "del" or "sub" or "sup" or "code" or "mark" or "small")
            {
                args.Tag.Replace([.. args.Tag.ChildNodes]);
                args.Cancel = true;
            }
            else if (args.Tag.LocalName is "div" or "blockquote" or "pre" or "h4" or "h5" or "h6")
            {
                // The words of two blocks must not run together.
                args.Tag.Replace([.. args.Tag.ChildNodes, args.Tag.Owner!.CreateElement("br")]);
                args.Cancel = true;
            }
        };
    }

    /// <inheritdoc />
    public string Sanitize(string html) => _sanitizer.Sanitize(html ?? string.Empty).Trim();

    /// <inheritdoc />
    public string SanitizeMessage(string html) => _messageSanitizer.Sanitize(html ?? string.Empty).Trim();

    /// <inheritdoc />
    public string SanitizeDocument(string html) => _documentSanitizer.Sanitize(html ?? string.Empty).Trim();

    /// <inheritdoc />
    public string ToText(string html)
    {
        var text = BlockEndPattern().Replace(html ?? string.Empty, "\n");
        text = WebUtility.HtmlDecode(TagPattern().Replace(text, string.Empty)).Replace(' ', ' ');
        var lines = text.Split('\n').Select(static line => SpacePattern().Replace(line, " ").Trim());
        return BlankLinesPattern().Replace(string.Join('\n', lines), "\n\n").Trim();
    }

    /// <inheritdoc />
    public bool IsEmpty(string html)
    {
        if (string.IsNullOrWhiteSpace(html) || ContentElementPattern().IsMatch(html))
        {
            return string.IsNullOrWhiteSpace(html);
        }

        var text = TagPattern().Replace(html, string.Empty).Replace("&nbsp;", " ", StringComparison.Ordinal);
        return string.IsNullOrWhiteSpace(text);
    }

    /// <summary>
    /// Applies the rules the allow-list cannot express.
    /// </summary>
    /// <param name="element">The element.</param>
    private static void Normalize(IElement element)
    {
        switch (element.LocalName)
        {
            case "img":
                if (!MediaUrls.TryParse(element.GetAttribute("src"), out _))
                {
                    element.Remove();
                    return;
                }

                if (element.HasAttribute("data-full") && !MediaUrls.TryParse(element.GetAttribute("data-full"), out _))
                {
                    element.RemoveAttribute("data-full");
                }

                element.SetAttribute("loading", "lazy");
                element.SetAttribute("decoding", "async");
                break;

            case "div":
                // The only block container of the editor is the gallery; anything else is unwrapped.
                if (element.GetAttribute("data-type") != "gallery")
                {
                    element.Replace([.. element.ChildNodes]);
                }

                break;

            case "a":
                NormalizeLink(element);
                break;
        }

        if (element.LocalName != "div")
        {
            element.RemoveAttribute("data-type");
        }
    }

    /// <summary>
    /// Opens a link to another site in a new tab without a referrer, a link of the cabinet itself in the same one. Which
    /// it is the address resolved as a browser resolves it decides (audit WEB-06): <c>//host</c>, <c>/\host</c> and
    /// <c>/&lt;tab&gt;/host</c> lead to another site as well, and are written out as what they are.
    /// </summary>
    /// <param name="link">The link.</param>
    private static void NormalizeLink(IElement link)
    {
        link.RemoveAttribute("target");
        link.RemoveAttribute("rel");
        if (link.GetAttribute("href") is not { } href)
        {
            return;
        }

        // A browser drops tabs and line breaks anywhere in an address and reads a backslash as a slash.
        var address = new string([.. href.Where(static c => !char.IsControl(c))]).Trim().Replace('\\', '/');
        if (address.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var absolute = address.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || address.StartsWith("https:", StringComparison.OrdinalIgnoreCase);
        var resolved = new Url(new Url($"https://{OwnHost}/"), address);
        if (resolved.IsInvalid || string.IsNullOrEmpty(resolved.HostName))
        {
            link.RemoveAttribute("href");
            return;
        }

        if (!absolute && string.Equals(resolved.HostName, OwnHost, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!absolute)
        {
            link.SetAttribute("href", resolved.Href);
        }

        link.SetAttribute("target", "_blank");
        link.SetAttribute("rel", "noopener noreferrer nofollow");
    }

    /// <summary>
    /// Matches elements that are content without text.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("<(img|hr|table)\\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ContentElementPattern();

    /// <summary>
    /// Matches a tag.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("<[^>]*>", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TagPattern();

    /// <summary>
    /// Matches the end of a block (and a line break), which separates lines of the visible text.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("<br\\s*/?>|</(p|li|pre|blockquote|h[1-6]|tr|div)>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BlockEndPattern();

    /// <summary>
    /// Matches a run of spaces and tabs.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("[ \\t\\r]+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex SpacePattern();

    /// <summary>
    /// Matches more than one empty line.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("\\n{3,}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex BlankLinesPattern();
}
