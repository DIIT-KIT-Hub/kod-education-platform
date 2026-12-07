using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.GenericAttributes;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Text;

/// <summary>
/// Renders Markdown with Markdig. Raw HTML and generic attributes are disabled, only http(s), mailto, tel and
/// site-relative URLs are kept, and the result passes the rich-text sanitizer like every other HTML of the system.
/// </summary>
/// <param name="sanitizer">The rich-text sanitizer.</param>
internal sealed class MarkdigRenderer(IRichTextSanitizer sanitizer) : IMarkdownRenderer
{
    /// <summary>
    /// The shared, thread-safe pipeline.
    /// </summary>
    private static readonly MarkdownPipeline Pipeline = CreatePipeline();

    /// <inheritdoc />
    public string ToHtml(string markdown)
    {
        var document = Markdown.Parse(markdown ?? string.Empty, Pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            if (!IsSafeUrl(link.Url))
            {
                link.Url = "#";
            }

            if (!link.IsImage)
            {
                link.GetAttributes().AddPropertyIfNotExist("rel", "noopener noreferrer nofollow");
            }
        }

        foreach (var autolink in document.Descendants<AutolinkInline>().Where(static a => !IsSafeUrl(a.Url)))
        {
            autolink.Url = "#";
        }

        // The article's title is the page's h1, and the allow-list keeps h2–h4: other levels move into that range.
        foreach (var heading in document.Descendants<HeadingBlock>())
        {
            heading.Level = Math.Clamp(heading.Level, 2, 4);
        }

        // The same allow-list as every other rich text: no attribute or element of the Markdown reaches the page unchecked.
        return sanitizer.Sanitize(document.ToHtml(Pipeline));
    }

    /// <summary>
    /// The pipeline: only the extensions whose elements the news allow-list keeps (tables, strikethrough, links, list
    /// numbering), no raw HTML and no generic attributes (<c>{onclick=…}</c>, <c>{#id .class}</c> would set any
    /// attribute; the line below removes them should a future extension bring them in).
    /// </summary>
    /// <returns>The pipeline.</returns>
    private static MarkdownPipeline CreatePipeline()
    {
        var builder = new MarkdownPipelineBuilder()
            .UsePipeTables()
            .UseGridTables()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .UseAutoLinks()
            .UseListExtras()
            .DisableHtml();
        builder.Extensions.RemoveAll(static extension => extension is GenericAttributesExtension);
        return builder.Build();
    }

    /// <summary>
    /// Allows only harmless URL schemes.
    /// </summary>
    /// <param name="url">The URL.</param>
    /// <returns><see langword="true"/> when the URL is safe.</returns>
    private static bool IsSafeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return false;
        }

        // Browsers read a backslash as a slash and drop tabs and line breaks inside an address, so "/\evil.com" or
        // "/<tab>/evil.com" would lead to another site: an address holding either is refused (review L13).
        var value = url.Trim();
        if (value.Any(static c => c == '\\' || char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            return false;
        }

        if (value.StartsWith('/') && !value.StartsWith("//", StringComparison.Ordinal))
        {
            return true;
        }

        return value.StartsWith('#')
            || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);
    }
}
