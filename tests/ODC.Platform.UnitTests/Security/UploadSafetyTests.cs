using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetVips;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Text;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.Processing.Core.Images;

namespace ODC.Platform.UnitTests.Security;

/// <summary>
/// Uploads and input (review step 5): file contents must match their extensions, large images are refused before they are
/// decoded, Markdown sets no attributes, U+0000 never reaches the database, and the storage sweeps what interrupted writes
/// left behind.
/// </summary>
public sealed class UploadSafetyTests
{
    [Theory]
    [InlineData("a.pdf", "%PDF-1.7\n")]
    [InlineData("a.docx", "PK\u0003\u0004rest")]
    [InlineData("a.odt", "PK\u0003\u0004mimetype")]
    [InlineData("a.rtf", "{\\rtf1\\ansi")]
    [InlineData("a.txt", "Звичайний текст")]
    [InlineData("a.gif", "GIF89a....")]
    [InlineData("a.mp4", "\0\0\0\u0018ftypmp42")]
    public void Content_that_matches_its_extension_passes(string fileName, string content)
        => Assert.True(FileSignatures.Matches(fileName, Encoding.Latin1.GetBytes(content)));

    [Theory]
    [InlineData("a.pdf", "<html><script>alert(1)</script>")]
    [InlineData("a.docx", "%PDF-1.7")]
    [InlineData("a.txt", "text\0with a NUL byte")]
    [InlineData("a.exe", "MZ")]
    public void Content_that_does_not_match_its_extension_fails(string fileName, string content)
        => Assert.False(FileSignatures.Matches(fileName, Encoding.Latin1.GetBytes(content)));

    [Fact]
    public async Task The_check_of_an_upload_rewinds_it()
    {
        using var content = new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.4 document"));

        Assert.True(await FileSignatures.MatchesAsync(content, "a.pdf", TestContext.Current.CancellationToken));
        Assert.Equal(0, content.Position);
    }

    [Fact]
    public async Task A_large_image_that_is_decoded_in_full_is_refused_before_decoding()
    {
        using var processor = new VipsImageProcessor(Options.Create(new ImageProcessingOptions()), NullLogger<VipsImageProcessor>.Instance);
        using var black = Image.Black(6000, 5000);
        using var png = new MemoryStream(black.PngsaveBuffer(compression: 9));

        var refused = await Assert.ThrowsAsync<ImageProcessingException>(() => processor.ProcessAsync(png, png.Length, MediaPurpose.Chat, null, TestContext.Current.CancellationToken));

        // Too large is another answer than "no photo" (review R3-C05): the person can shrink it.
        Assert.Equal("image_too_complex", refused.ToError().Code);
    }

    [Fact]
    public void The_whole_frame_of_a_phone_camera_is_taken_and_a_larger_photo_is_not()
    {
        // Review R4-D04: 8192 × 6144, the frame of a 50-megapixel sensor, is 50 331 648 pixels, over the former 50 million.
        using var frame = Image.Black(8192, 6144);
        using var larger = Image.Black(8192, 8192);

        Assert.Null(ImageEncoder.RefusalOf(frame.JpegsaveBuffer()));
        Assert.Equal(ImageVerdict.TooManyPixels, ImageEncoder.RefusalOf(larger.JpegsaveBuffer()));
    }

    [Fact]
    public void A_photo_its_decoder_keeps_whole_has_the_lower_limit_r8_e03()
    {
        // 6000 × 5000 is 30 million pixels, over the 25 million of what is decoded in full; in colour, since a grey JPEG has one component.
        using var black = Image.Black(6000, 5000, bands: 3);
        using var large = black.Copy(interpretation: Enums.Interpretation.Srgb);
        using var small = large.ExtractArea(0, 0, 4000, 3000);

        Assert.Null(ImageEncoder.RefusalOf(large.JpegsaveBuffer()));
        Assert.Null(ImageEncoder.RefusalOf(large.WebpsaveBuffer()));
        Assert.Equal(ImageVerdict.TooManyPixels, ImageEncoder.RefusalOf(large.JpegsaveBuffer(interlace: true)));
        Assert.Equal(ImageVerdict.TooManyPixels, ImageEncoder.RefusalOf(large.WebpsaveBuffer(lossless: true)));

        // Such photos of an ordinary size are taken as before.
        Assert.Null(ImageEncoder.RefusalOf(small.JpegsaveBuffer(interlace: true)));
        Assert.Null(ImageEncoder.RefusalOf(small.WebpsaveBuffer(lossless: true)));
    }

    [Theory]
    [InlineData("FFD8 FFC0000B0800010001 01 011100 FFDA0008 01 0100003F00", true)] // one component in one scan
    [InlineData("FFD8 FFE00004AAAA 00FF00 FFFF C0000B0800010001 01 011100 FFDA0008 01 0100003F00", true)] // garbage and fill bytes the decoder passes over
    [InlineData("FFD8 FFC200110800010001 03 011100 021100 031100 FFDA000C 03 010002000300 000000", false)] // progressive
    [InlineData("FFD8 FFC000110800010001 03 011100 021100 031100 FFDA0008 01 0100003F00", false)] // sequential in several scans
    [InlineData("FFD8 FFC0000B0800010001 01 011100", false)] // no scan
    [InlineData("FFD8 FFE0FFFF00", false)] // cut off
    [InlineData("FFD8", false)]
    public void Only_a_jpeg_of_one_scan_is_shrunk_as_it_is_read_r8_e03(string file, bool expected)
        => Assert.Equal(expected, ShrinkOnLoad.AppliesToJpeg(Convert.FromHexString(file.Replace(" ", string.Empty, StringComparison.Ordinal))));

    [Theory]
    [InlineData("RIFF....WEBPVP8 \u0002\0\0\0ab", true)]
    [InlineData("RIFF....WEBPVP8X\u0002\0\0\0abICCP\u0001\0\0\0a\0ALPH\u0002\0\0\0abVP8 \u0002\0\0\0ab", true)]
    [InlineData("RIFF....WEBPVP8L\u0002\0\0\0ab", false)]
    [InlineData("RIFF....WEBPVP8X\u0002\0\0\0abANIM\u0002\0\0\0abANMF\u0002\0\0\0ab", false)]
    [InlineData("RIFF....WEBPVP8X\u00ff\u00ff\u00ff\u00ffab", false)]
    [InlineData("RIFF....WEBP", false)]
    public void Only_one_lossy_webp_picture_is_shrunk_as_it_is_read_r8_e03(string file, bool expected)
        => Assert.Equal(expected, ShrinkOnLoad.AppliesToWebp(Encoding.Latin1.GetBytes(file)));

    [Fact]
    public void A_refused_image_of_several_is_named()
    {
        // Review R3-D04: a message takes ten files, and the refusal did not say which of them to shrink.
        var refused = new ImageProcessingException("The image has too many pixels.");

        Assert.Contains("«відпустка.jpg»", refused.ToError("відпустка.jpg").Message, StringComparison.Ordinal);
        Assert.Equal("image_too_complex", refused.ToError("відпустка.jpg").Code);
        Assert.DoesNotContain("«", refused.ToError().Message, StringComparison.Ordinal);
        Assert.DoesNotContain("відпустка", new ImageProcessingException("The image queue is full.") { Busy = true }.ToError("відпустка.jpg").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Markdown_sets_no_attributes_and_keeps_to_the_allowed_elements()
    {
        var renderer = new MarkdigRenderer(new RichTextSanitizer());

        var html = renderer.ToHtml("# Заголовок {onclick=alert(1) #x .y}\n\n[посилання](https://example.com){onmouseover=alert(2)}\n\n~~закреслено~~\n\n![](https://evil.example/pixel.png)");

        // The attribute syntax stays as text; no element carries an attribute of it.
        Assert.DoesNotMatch("<[^>]*\\s(on\\w+|id|class)=", html);
        Assert.Contains("{onclick=alert(1) #x .y}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", html, StringComparison.Ordinal);
        Assert.Contains("<h2>", html, StringComparison.Ordinal);
        Assert.Contains("<del>закреслено</del>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void U0000_is_found_in_text_contracts_lists_and_file_names()
    {
        Assert.False(NulCharacters.Contains(new Credentials("nobody@example.com", "secret"), 0));
        Assert.False(NulCharacters.Contains(new List<string> { "a.pdf", "b.pdf" }, 0));
        Assert.True(NulCharacters.Contains("a\0b", 0));
        Assert.True(NulCharacters.Contains(new Credentials("nobody\0@example.com", "secret"), 0));
        Assert.True(NulCharacters.Contains(new List<string> { "a.pdf", "b\0.pdf" }, 0));
        Assert.True(NulCharacters.Contains(new FormFile(Stream.Null, 0, 0, "file", "a\0.pdf"), 0));
        Assert.False(NulCharacters.Contains(42, 0));
    }

    [Fact]
    public void Temporary_files_older_than_the_grace_are_swept()
    {
        using var folder = new TemporaryFolder();
        var old = Path.Combine(folder.Path, "orgs", "a", "documents", "x.tmp");
        var fresh = Path.Combine(folder.Path, "platform", "media", "ab", "y.tmp");
        var kept = Path.Combine(folder.Path, "platform", "media", "ab", "abc");
        foreach (var path in new[] { old, fresh, kept })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }

        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
        File.SetLastWriteTimeUtc(kept, DateTime.UtcNow.AddDays(-2));

        var deleted = MediaCleanupService.SweepTemporaryFiles(folder.Path, DateTimeOffset.UtcNow.AddDays(-1));

        Assert.Equal(1, deleted);
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
        Assert.True(File.Exists(kept));
    }

    /// <summary>
    /// A contract with texts.
    /// </summary>
    /// <param name="Email">The address.</param>
    /// <param name="Password">The password.</param>
    private sealed record Credentials(string Email, string Password);
}
