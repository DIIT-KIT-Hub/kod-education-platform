using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NetVips;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.UnitTests.Infrastructure.Media;

public sealed class ImageProcessorTests : IDisposable
{
    /// <summary>
    /// The processor under test (real libvips).
    /// </summary>
    private readonly VipsImageProcessor _processor = Processor(new ImageProcessingOptions());

    public void Dispose() => _processor.Dispose();

    [Theory]
    [InlineData(".jpg")]
    [InlineData(".png")]
    [InlineData(".webp")]
    [InlineData(".gif")]
    [InlineData(".avif")]
    public async Task Converts_photos_to_avif_within_the_size_budget(string format)
    {
        var result = await ProcessAsync(Photo(2400, 1600, format), MediaPurpose.News);

        Assert.NotNull(result);
        Assert.InRange(Math.Max(result.Width, result.Height), 320, 1600);
        Assert.InRange(result.Main.Length, 1, 100 * 1024);
        Assert.True(IsAvif(result.Main));
        Assert.True(IsAvif(result.Thumbnail));
    }

    [Fact]
    public async Task Avatars_are_square_and_follow_the_chosen_crop()
    {
        var result = await ProcessAsync(Photo(3000, 2000, ".jpg"), MediaPurpose.Avatar, new ImageCrop(0.5, 0.25, 0.25, 0.375));

        Assert.NotNull(result);
        Assert.Equal(320, result.Width);
        Assert.Equal(320, result.Height);
        Assert.InRange(result.Main.Length, 1, 40 * 1024);
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>")]
    [InlineData("not an image at all")]
    public async Task Rejects_anything_but_photo_formats(string content)
    {
        var result = await ProcessAsync(Encoding.UTF8.GetBytes(content), MediaPurpose.News);

        Assert.Null(result);
    }

    [Theory]
    [InlineData(MediaPurpose.Chat)]
    [InlineData(MediaPurpose.News)]
    [InlineData(MediaPurpose.Avatar)]
    public async Task Photos_that_wait_for_their_turn_are_not_read_into_memory(MediaPurpose purpose)
    {
        // Review R4-C01: every photo sent stood in memory, twice, while one was processed.
        using var processor = Processor(new ImageProcessingOptions { Concurrent = 1, ConcurrentProfilePhotos = 1 });
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var photo = Photo(64, 64, ".png");
        var uploads = Enumerable.Range(0, 5).Select(_ => new HeldUpload(photo, release.Task)).ToList();

        // Each call runs until it waits: the first for its upload, the others for their turn.
        var work = uploads.Select(upload => processor.ProcessAsync(upload, upload.Length, purpose, null, TestContext.Current.CancellationToken)).ToList();

        Assert.Equal([true, false, false, false, false], uploads.Select(static u => u.IsAskedFor));
        release.SetResult();
        Assert.All(await Task.WhenAll(work), static image => Assert.NotNull(image));
        Assert.All(uploads, static u => Assert.Equal(u.Length, u.Position));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task An_upload_of_another_length_than_it_was_said_to_have_is_no_image(int difference)
    {
        using var upload = new MemoryStream(Photo(64, 64, ".png"));

        var result = await _processor.ProcessAsync(upload, difference == 0 ? 0 : upload.Length + difference, MediaPurpose.News, null, TestContext.Current.CancellationToken);

        Assert.Null(result);
    }

    [Fact]
    public void The_places_follow_the_settings_and_a_person_never_has_more_than_the_server()
    {
        var processors = new ImageProcessingOptions();
        Assert.Equal(Math.Max(1, Environment.ProcessorCount / 2), processors.ImagePlaces());
        Assert.Equal(Math.Max(1, Environment.ProcessorCount / 4), processors.ProfilePhotoPlaces());
        Assert.InRange(processors.PersonPlaces(), 1, processors.ImagePlaces());

        var configured = new ImageProcessingOptions { Concurrent = 3, ConcurrentProfilePhotos = 2, PerPerson = 8 };
        Assert.Equal((3, 2, 3), (configured.ImagePlaces(), configured.ProfilePhotoPlaces(), configured.PersonPlaces()));
    }

    /// <summary>
    /// Creates a processor.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The processor.</returns>
    private static VipsImageProcessor Processor(ImageProcessingOptions options) => new(Options.Create(options), NullLogger<VipsImageProcessor>.Instance);

    /// <summary>
    /// Creates a test photo: blurred colour noise compresses about as badly as a real photo.
    /// </summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="format">The file extension of the encoding.</param>
    /// <returns>The encoded image.</returns>
    private static byte[] Photo(int width, int height, string format)
    {
        using var red = Image.Gaussnoise(width, height, mean: 128, sigma: 60);
        using var green = Image.Gaussnoise(width, height, mean: 110, sigma: 60);
        using var blue = Image.Gaussnoise(width, height, mean: 90, sigma: 60);
        using var bands = red.Bandjoin(green, blue);
        using var soft = bands.Gaussblur(2);
        using var photo = soft.Cast(Enums.BandFormat.Uchar).Copy(interpretation: Enums.Interpretation.Srgb);
        return photo.WriteToBuffer(format);
    }

    /// <summary>
    /// Determines whether bytes are an AVIF file (ISO BMFF <c>ftyp</c> box with the <c>avif</c> brand).
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <returns><see langword="true"/> for AVIF.</returns>
    private static bool IsAvif(byte[] data) => data.Length > 12 && Encoding.ASCII.GetString(data, 4, 8) is "ftypavif" or "ftypavis";

    /// <summary>
    /// Processes an image.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="crop">The chosen part.</param>
    /// <returns>The renditions.</returns>
    private async Task<ProcessedImage?> ProcessAsync(byte[] content, MediaPurpose purpose, ImageCrop? crop = null)
    {
        using var upload = new MemoryStream(content);
        return await _processor.ProcessAsync(upload, upload.Length, purpose, crop, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// An upload whose content comes only once the test lets it, and that tells whether anybody asked for it.
    /// </summary>
    /// <param name="content">The file.</param>
    /// <param name="release">Completes when the content may be read.</param>
    private sealed class HeldUpload(byte[] content, Task release) : MemoryStream(content)
    {
        /// <summary>
        /// Gets a value indicating whether a read began.
        /// </summary>
        public bool IsAskedFor { get; private set; }

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            IsAskedFor = true;
            await release.WaitAsync(cancellationToken);
            return await base.ReadAsync(buffer, cancellationToken);
        }
    }
}
