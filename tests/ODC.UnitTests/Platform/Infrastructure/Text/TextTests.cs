using ODC.Platform.Infrastructure.Text;
using ODC.Platform.Shared.Text;

namespace ODC.UnitTests.Platform.Infrastructure.Text;

/// <summary>
/// Text helpers: the official transliteration of slugs and Markdown without raw HTML.
/// </summary>
public sealed class TextTests
{
    [Theory]
    [InlineData("Запущено Кабінет організаційних документів", "zapushcheno-kabinet-orhanizatsiinykh-dokumentiv")]
    [InlineData("Їжак і Юлія", "yizhak-i-yuliia")]
    [InlineData("Наукова конференція «Цифрова трансформація»", "naukova-konferentsiia-tsyfrova-transformatsiia")]
    [InlineData("!!!", "item")]
    public void Slug_uses_the_official_transliteration(string title, string expected)
        => Assert.Equal(expected, Slug.From(title));

    [Fact]
    public void Markdown_never_outputs_raw_html_or_script_urls()
    {
        var renderer = new MarkdigRenderer(new RichTextSanitizer());

        var html = renderer.ToHtml("<script>alert(1)</script>\n\n[x](javascript:alert(1)) [ok](https://example.com)");

        Assert.DoesNotContain("<script>", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"https://example.com\"", html, StringComparison.Ordinal);
        Assert.Contains("noopener", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/\\evil.com")]
    [InlineData("//evil.com")]
    [InlineData("<https:\\\\evil.com>")]
    public void Markdown_keeps_no_link_that_leads_to_another_site(string url)
    {
        var renderer = new MarkdigRenderer(new RichTextSanitizer());

        var html = renderer.ToHtml(url.StartsWith('<') ? url : $"[x]({url}) [own](/documents)");

        Assert.DoesNotContain("evil.com\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("href=\"/\\", html, StringComparison.Ordinal);
    }
}
