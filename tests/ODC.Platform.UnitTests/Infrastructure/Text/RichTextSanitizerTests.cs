using ODC.Platform.Infrastructure.Text;
using ODC.SharedKernel.Media;

namespace ODC.Platform.UnitTests.Infrastructure.Text;

public sealed class RichTextSanitizerTests
{
    /// <summary>
    /// The sanitizer under test.
    /// </summary>
    private readonly RichTextSanitizer _sanitizer = new();

    [Fact]
    public void Keeps_the_markup_of_the_editor()
    {
        var image = MediaUrls.Of(Guid.CreateVersion7());
        var html = $"<h2 style=\"text-align: center\">Заголовок</h2><p><strong>Жирний</strong> <a href=\"https://example.com\">посилання</a></p>"
            + $"<ul><li>Пункт</li></ul><blockquote><p>Цитата</p></blockquote><div data-type=\"gallery\"><img src=\"{image}/thumb\" data-full=\"{image}\"></div>"
            + "<table><tbody><tr><th>А</th><td>Б</td></tr></tbody></table>";

        var clean = _sanitizer.Sanitize(html);

        Assert.Contains("<h2 style=\"text-align: center\">", clean, StringComparison.Ordinal);
        Assert.Contains("<div data-type=\"gallery\">", clean, StringComparison.Ordinal);
        Assert.Contains($"data-full=\"{image}\"", clean, StringComparison.Ordinal);
        Assert.Contains("loading=\"lazy\"", clean, StringComparison.Ordinal);
        Assert.Contains("rel=\"noopener noreferrer nofollow\"", clean, StringComparison.Ordinal);
        Assert.Contains("<th>А</th>", clean, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<script>alert(1)</script><p>Текст</p>", "script")]
    [InlineData("<p onclick=\"alert(1)\">Текст</p>", "onclick")]
    [InlineData("<a href=\"javascript:alert(1)\">x</a>", "javascript")]
    [InlineData("<img src=\"https://evil.example/a.png\"><p>Текст</p>", "evil")]
    [InlineData("<img src=\"/media/0123/../../secret\"><p>Текст</p>", "secret")]
    [InlineData("<p style=\"background:url(https://evil.example)\">Текст</p>", "evil")]
    [InlineData("<div class=\"x\"><p>Текст</p></div>", "div")]
    [InlineData("<iframe src=\"https://example.com\"></iframe><p>Текст</p>", "iframe")]
    public void Removes_everything_else(string html, string forbidden)
    {
        var clean = _sanitizer.Sanitize(html);

        Assert.DoesNotContain(forbidden, clean, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("//evil.example/login")]
    [InlineData("/\\evil.example/login")]
    [InlineData("\\\\evil.example/login")]
    [InlineData("\\/evil.example/login")]
    [InlineData("/&#9;/evil.example/login")]
    [InlineData("/&#10;\\evil.example/login")]
    [InlineData(" //evil.example/login")]
    [InlineData("///evil.example/login")]
    [InlineData("https://evil.example/login")]
    [InlineData("HTTPS://evil.example/login")]
    [InlineData("https:\\\\evil.example/login")]
    public void A_link_that_leads_to_another_site_opens_in_a_new_tab_however_it_is_written(string href)
    {
        foreach (var clean in new[] { _sanitizer.Sanitize($"<p><a href=\"{href}\">Документ</a></p>"), _sanitizer.SanitizeMessage($"<p><a href=\"{href}\" target=\"_self\" rel=\"opener\">Документ</a></p>") })
        {
            // Either the address is gone, or the link opens apart from the cabinet.
            if (clean.Contains("href", StringComparison.Ordinal))
            {
                Assert.Contains("target=\"_blank\"", clean, StringComparison.Ordinal);
                Assert.Contains("rel=\"noopener noreferrer nofollow\"", clean, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void A_protocol_relative_link_is_written_out_with_its_site()
    {
        Assert.Contains("href=\"https://evil.example/login\"", _sanitizer.SanitizeMessage("<a href=\"//evil.example/login\">x</a>"), StringComparison.Ordinal);
        Assert.Contains("href=\"https://evil.example/login\"", _sanitizer.SanitizeMessage("<a href=\"/\\evil.example/login\">x</a>"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/documents/1?tab=route#signers")]
    [InlineData("/%2F%2Fevil.example")]
    [InlineData("/%5Cevil.example")]
    [InlineData("#comment-1")]
    [InlineData("mailto:office@example.com")]
    [InlineData("tel:+380501234567")]
    public void A_link_of_the_cabinet_stays_in_its_tab(string href)
    {
        Assert.Equal($"<a href=\"{href}\">x</a>", _sanitizer.SanitizeMessage($"<a href=\"{href}\" target=\"_blank\" rel=\"opener\">x</a>"));
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("<p></p><p> &nbsp;</p>", true)]
    [InlineData("<p>Текст</p>", false)]
    [InlineData("<hr>", false)]
    public void Detects_empty_text(string html, bool empty)
    {
        Assert.Equal(empty, _sanitizer.IsEmpty(_sanitizer.Sanitize(html)));
    }

    [Fact]
    public void Finds_uploaded_images_in_html()
    {
        Guid first = Guid.CreateVersion7(), second = Guid.CreateVersion7();
        var html = $"<img src=\"{MediaUrls.ThumbnailOf(first)}\" data-full=\"{MediaUrls.Of(first)}\"><img src=\"{MediaUrls.Of(second)}\">";

        Assert.True(MediaUrls.IdsIn(html).SetEquals([first, second]));
        Assert.True(MediaUrls.TryParse(MediaUrls.ThumbnailOf(second), out var parsed));
        Assert.Equal(second, parsed);
        Assert.False(MediaUrls.TryParse("/media/not-an-id", out _));
    }

    [Theory]
    [InlineData("<h1 style=\"text-align: center\">а</h1><p><strong>б</strong><em>в</em><u>г</u></p>", "<h1 style=\"text-align: center\">а</h1><p><strong>б</strong><em>в</em><u>г</u></p>")]
    [InlineData("<p><a href=\"https://example.com\">сайт</a><img src=\"https://example.com/a.png\"></p>", "<p>сайт</p>")]
    [InlineData("<p><span style=\"color: red\">а</span></p><script>alert(1)</script>", "<p>а</p>")]
    [InlineData("<table><tbody><tr><td colspan=\"2\" onclick=\"a()\">а</td></tr></tbody></table>", "<table><tbody><tr><td colspan=\"2\">а</td></tr></tbody></table>")]
    [InlineData("<ol start=\"3\"><li><p>а</p></li></ol>", "<ol start=\"3\"><li><p>а</p></li></ol>")]
    public void A_text_of_a_document_keeps_only_what_its_PDF_shows(string html, string expected)
        => Assert.Equal(expected, _sanitizer.SanitizeDocument(html));
}
