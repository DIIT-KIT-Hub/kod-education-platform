using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;

namespace ODC.Platform.UnitTests.Infrastructure.Media;

/// <summary>
/// One person's burst of images waits behind itself and never takes the places the others need.
/// </summary>
public sealed class FairImageProcessorTests : IDisposable
{
    /// <summary>
    /// How long the tests wait for background work.
    /// </summary>
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>
    /// The shares: one image and one photo in work per person, two more waiting.
    /// </summary>
    private readonly ImageFairness _fairness = new(imagesPerPerson: 1, photosPerPerson: 1, queuePerPerson: 2);

    /// <summary>
    /// The shared processor, held until the test lets an image go.
    /// </summary>
    private readonly HeldProcessor _inner = new();

    public void Dispose() => _fairness.Dispose();

    [Fact]
    public async Task A_burst_of_one_person_works_one_image_at_a_time_and_the_overflow_is_refused_at_once()
    {
        var person = Guid.NewGuid();
        var first = Start(person, MediaPurpose.News);
        await Eventually.UntilAsync(() => _inner.Running == 1, Wait, "the first image to be worked on");
        var second = Start(person, MediaPurpose.News);
        var third = Start(person, MediaPurpose.News);

        // The line of the person is full (two waiting): the next image is refused without waiting for the shared queue, and
        // before a byte of it is read (review R4-C01).
        using var upload = new MemoryStream([1, 2, 3]);
        var refused = await Assert.ThrowsAsync<ImageProcessingException>(() => Process(person, MediaPurpose.News, upload));
        Assert.True(refused.Busy);
        Assert.Equal(0, upload.Position);
        Assert.Equal(1, _inner.Running);

        _inner.ReleaseAll();
        await Task.WhenAll(first, second, third);
        Assert.Equal(1, _inner.MostAtOnce);
    }

    [Fact]
    public async Task Another_person_is_served_while_the_first_has_filled_their_own_line()
    {
        var burst = Guid.NewGuid();
        var first = Start(burst, MediaPurpose.News);
        await Eventually.UntilAsync(() => _inner.Running == 1, Wait, "the first image to be worked on");
        var waiting = new[] { Start(burst, MediaPurpose.News), Start(burst, MediaPurpose.News) };
        await Assert.ThrowsAsync<ImageProcessingException>(() => Process(burst, MediaPurpose.News));

        var other = Start(Guid.NewGuid(), MediaPurpose.News);

        await Eventually.UntilAsync(() => _inner.Running == 2, Wait, "the other person's image to be worked on beside the burst's");
        _inner.ReleaseAll();
        await Task.WhenAll([first, other, .. waiting]);
    }

    [Fact]
    public async Task A_profile_photo_is_counted_apart_from_the_news_and_chat_images_of_the_person()
    {
        var person = Guid.NewGuid();
        var image = Start(person, MediaPurpose.News);
        await Eventually.UntilAsync(() => _inner.Running == 1, Wait, "the image to be worked on");

        var photo = Start(person, MediaPurpose.Avatar);

        await Eventually.UntilAsync(() => _inner.Running == 2, Wait, "the photo to be worked on beside the image");
        _inner.ReleaseAll();
        await Task.WhenAll(image, photo);
    }

    [Fact]
    public async Task The_servers_own_work_has_no_person_and_is_not_limited()
    {
        var calls = new[] { StartAs(null, MediaPurpose.News), StartAs(null, MediaPurpose.News), StartAs(null, MediaPurpose.News), StartAs(null, MediaPurpose.News) };

        await Eventually.UntilAsync(() => _inner.Running == 4, Wait, "all four to be worked on");
        _inner.ReleaseAll();
        await Task.WhenAll(calls);
    }

    [Fact]
    public async Task A_place_is_given_back_when_the_work_fails()
    {
        var person = Guid.NewGuid();
        _inner.Fail = true;
        for (var attempt = 0; attempt < 5; attempt++)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => Process(person, MediaPurpose.News));
        }

        _inner.Fail = false;
        var image = Start(person, MediaPurpose.News);
        await Eventually.UntilAsync(() => _inner.Running == 1, Wait, "the image to be worked on after the failures");
        _inner.ReleaseAll();
        await image;
    }

    /// <summary>
    /// Starts an image of a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="purpose">The purpose.</param>
    /// <returns>The running work.</returns>
    private Task<ProcessedImage?> Start(Guid person, MediaPurpose purpose) => StartAs(person, purpose);

    /// <summary>
    /// Starts an image of a person or of the server.
    /// </summary>
    /// <param name="person">The person, or null for the server's own work.</param>
    /// <param name="purpose">The purpose.</param>
    /// <returns>The running work.</returns>
    private Task<ProcessedImage?> StartAs(Guid? person, MediaPurpose purpose) => Process(person, purpose);

    /// <summary>
    /// Processes an image as a person.
    /// </summary>
    /// <param name="person">The person.</param>
    /// <param name="purpose">The purpose.</param>
    /// <param name="upload">The upload; none for one byte.</param>
    /// <returns>The task.</returns>
    private Task<ProcessedImage?> Process(Guid? person, MediaPurpose purpose, Stream? upload = null)
    {
        var source = upload ?? new MemoryStream([1]);
        return new FairImageProcessor(_inner, new Person(person), _fairness).ProcessAsync(source, source.Length, purpose, null, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// A processor that keeps every image until the test releases them.
    /// </summary>
    private sealed class HeldProcessor : IImageProcessor
    {
        /// <summary>
        /// Lets the held images go.
        /// </summary>
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>
        /// The lock of the counters.
        /// </summary>
        private readonly Lock _lock = new();

        /// <summary>
        /// The images in work.
        /// </summary>
        private int _running;

        /// <summary>
        /// The most images that were in work together.
        /// </summary>
        private int _most;

        /// <summary>
        /// Gets the images in work now.
        /// </summary>
        public int Running
        {
            get
            {
                lock (_lock)
                {
                    return _running;
                }
            }
        }

        /// <summary>
        /// Gets the most images that were in work together.
        /// </summary>
        public int MostAtOnce
        {
            get
            {
                lock (_lock)
                {
                    return _most;
                }
            }
        }

        /// <summary>
        /// Gets or sets a value indicating whether the work fails at once.
        /// </summary>
        public bool Fail { get; set; }

        /// <summary>
        /// Lets every held image go.
        /// </summary>
        public void ReleaseAll() => _release.TrySetResult();

        /// <inheritdoc />
        public async Task<ProcessedImage?> ProcessAsync(Stream source, long length, MediaPurpose purpose, ImageCrop? crop, CancellationToken cancellationToken)
        {
            if (Fail)
            {
                throw new InvalidOperationException("The work failed.");
            }

            lock (_lock)
            {
                _running++;
                _most = Math.Max(_most, _running);
            }

            try
            {
                await _release.Task.WaitAsync(cancellationToken);
                return null;
            }
            finally
            {
                lock (_lock)
                {
                    _running--;
                }
            }
        }
    }

    /// <summary>
    /// A user with only an identifier.
    /// </summary>
    /// <param name="id">The identifier, or null for no user.</param>
    private sealed class Person(Guid? id) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => id is not null;

        /// <inheritdoc />
        public Guid? Id => id;

        /// <inheritdoc />
        public string? DisplayName => null;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions => new HashSet<string>();

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
