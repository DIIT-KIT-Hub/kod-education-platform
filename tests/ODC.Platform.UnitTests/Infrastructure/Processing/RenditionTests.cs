using System.Buffers.Binary;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Protocol;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// The strict reader of the renditions: it takes what our encoder writes and nothing that differs from it.
/// </summary>
public sealed class RenditionTests
{
    [Theory]
    [InlineData("plain.png", ImageKind.News)]
    [InlineData("plain.png", ImageKind.Avatar)]
    [InlineData("rotated.jpg", ImageKind.Chat)]
    [InlineData("cmyk.jpg", ImageKind.News)]
    [InlineData("animated.gif", ImageKind.Chat)]
    [InlineData("polyglot.jpg", ImageKind.News)]
    public async Task What_the_encoder_writes_passes(string file, ImageKind kind)
    {
        var image = await ProcessingFixture.EncodeAsync(file, kind);

        Assert.True(RenditionCheck.Passes(kind, image));
        Assert.True(RenditionCheck.Passes(kind, RenditionFrame.Read(RenditionFrame.Write(image))!));
    }

    [Fact]
    public async Task A_rotated_photo_comes_out_upright_and_nothing_of_a_polyglot_is_left()
    {
        var rotated = await ProcessingFixture.EncodeAsync("rotated.jpg", ImageKind.News);
        var polyglot = await ProcessingFixture.EncodeAsync("polyglot.jpg", ImageKind.News);

        Assert.True(rotated.Height > rotated.Width);
        Assert.Equal(-1, polyglot.Main.AsSpan().IndexOf("script"u8));
        Assert.Equal(-1, polyglot.Main.AsSpan().IndexOf("payload"u8));
    }

    [Fact]
    public async Task A_rendition_that_was_touched_is_refused()
    {
        var image = await ProcessingFixture.EncodeAsync("plain.png", ImageKind.News);
        var main = image.Main;
        byte[] page = [.. "<html><script>alert(1)</script></html>"u8];
        byte[] box = [0, 0, 0, 16, .. "free"u8, .. "<script>"u8];

        // The page goes into the picture's own data, whose box is made larger for it: the locations do not cover it.
        byte[] hidden = [.. main, .. page];
        var data = main.AsSpan().LastIndexOf("mdat"u8) - 4;
        BinaryPrimitives.WriteInt32BigEndian(hidden.AsSpan(data), hidden.Length - data);
        byte[] sequence = [.. main];
        "avis"u8.CopyTo(sequence.AsSpan(8));

        byte[][] touched = [[], page, main[..^1], main[..64], [.. main, 0], [.. main, .. page], [.. main, .. box], [.. box, .. main], hidden, sequence];

        Assert.All(touched, bytes => Assert.False(RenditionCheck.Passes(ImageKind.News, image with { Main = bytes })));
        Assert.All(touched, bytes => Assert.False(RenditionCheck.Passes(ImageKind.News, image with { Thumbnail = bytes })));
    }

    [Fact]
    public async Task A_rendition_of_another_size_than_told_is_refused()
    {
        var image = await ProcessingFixture.EncodeAsync("plain.png", ImageKind.News);
        var large = new byte[ImagePreset.Of(ImageKind.News).HardLimit + 1];
        image.Main.CopyTo(large, 0);

        Assert.False(RenditionCheck.Passes(ImageKind.News, image with { Width = image.Width + 1 }));
        Assert.False(RenditionCheck.Passes(ImageKind.News, image with { Main = large }));
    }

    [Fact]
    public async Task Every_cut_of_a_rendition_is_refused_without_an_exception()
    {
        var main = (await ProcessingFixture.EncodeAsync("plain.png", ImageKind.News)).Main;

        Assert.All(Enumerable.Range(0, main.Length), length => Assert.False(AvifFile.TryReadSize(main.AsSpan(0, length), out _, out _)));
    }

    [Fact]
    public void A_frame_must_hold_exactly_what_it_says()
    {
        var frame = RenditionFrame.Write(new EncodedImage([1, 2, 3], [4, 5], 30, 20));
        var read = RenditionFrame.Read(frame);

        Assert.NotNull(read);
        Assert.Equal([1, 2, 3], read.Main);
        Assert.Equal([4, 5], read.Thumbnail);
        Assert.Equal((30, 20), (read.Width, read.Height));
        Assert.Null(RenditionFrame.Read([.. frame, 0]));
        Assert.Null(RenditionFrame.Read(frame.AsSpan(0, frame.Length - 1)));

        // Every field of the header with a value it never has: the beginning, the version, the sizes, both lengths.
        Assert.All(
            Enumerable.Range(0, RenditionFrame.HeaderLength / 4),
            field =>
            {
                byte[] changed = [.. frame];
                BinaryPrimitives.WriteInt32BigEndian(changed.AsSpan(field * 4), -1);
                Assert.Null(RenditionFrame.Read(changed));
            });
    }

    [Theory]
    [InlineData("0.1,0.2,0.5,0.5", true)]
    [InlineData("0,0,1,1", true)]
    [InlineData("0.6,0,0.5,1", false)]
    [InlineData("0,0,0,1", false)]
    [InlineData("-0.1,0,1,1", false)]
    [InlineData("NaN,0,1,1", false)]
    [InlineData("0,0,1", false)]
    [InlineData("0,0,1,1,1", false)]
    [InlineData("0, 0,1,1", false)]
    [InlineData("1e-1,0,0.5,1", false)]
    public void An_area_is_four_fractions_of_the_image(string text, bool isRight)
        => Assert.Equal(isRight, ImageRequest.TryParse(text, out _));

    [Fact]
    public void An_area_survives_the_way()
    {
        var area = new ImageArea(1 / 3d, 0, 2 / 3d, 0.123456789);

        Assert.True(ImageRequest.TryParse(ImageRequest.Format(area), out var read));
        Assert.Equal(area.Left, read.Left, 9);
        Assert.Equal(area.Width, read.Width, 9);
        Assert.Equal(area.Height, read.Height, 9);
    }
}
