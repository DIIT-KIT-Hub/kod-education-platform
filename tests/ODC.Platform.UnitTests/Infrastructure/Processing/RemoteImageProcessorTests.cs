using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Media;
using ODC.Platform.Infrastructure.Processing;
using ODC.Platform.Shared.Domain.Media;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Protocol;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Processing;

/// <summary>
/// Images encoded by the processing service: what the cabinet makes of its answers, whatever they are.
/// </summary>
public sealed class RemoteImageProcessorTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_request_names_the_kind_the_area_and_the_length_and_the_answer_is_taken()
    {
        var expected = await ProcessingFixture.EncodeAsync("plain.png", ImageKind.News);
        var upload = ProcessingFixture.File("plain.png");
        HttpRequestMessage? sent = null;
        byte[] body = [];
        var client = ProcessingFixture.Client(async (request, token) =>
        {
            sent = request;
            body = await request.Content!.ReadAsByteArrayAsync(token);
            return Answer(RenditionFrame.Write(expected));
        });

        using var source = new MemoryStream(upload);
        var image = await ProcessingFixture.Processor(client).ProcessAsync(source, upload.Length, MediaPurpose.News, new ImageCrop(0.25, 0, 0.5, 1), Token);

        Assert.NotNull(image);
        Assert.Equal(expected.Main, image.Main);
        Assert.Equal(expected.Thumbnail, image.Thumbnail);
        Assert.Equal(upload, body);
        Assert.True(source.CanRead);
        Assert.NotNull(sent);
        Assert.Equal(new Uri("https://processing.test:8443/v1/images"), sent.RequestUri);
        Assert.Equal((HttpVersion.Version20, HttpVersionPolicy.RequestVersionExact), (sent.Version, sent.VersionPolicy));
        Assert.Equal("news", Assert.Single(sent.Headers.GetValues(ProcessingHeaders.ImageKind)));
        Assert.True(ImageRequest.TryParse(Assert.Single(sent.Headers.GetValues(ProcessingHeaders.ImageArea)), out var area));
        Assert.Equal(new ImageArea(0.25, 0, 0.5, 1), area);
    }

    [Fact]
    public async Task An_answer_that_is_no_rendition_is_never_kept()
    {
        var right = await ProcessingFixture.EncodeAsync("plain.png", ImageKind.News);
        byte[] page = [.. "<html><script>alert(1)</script></html>"u8];
        byte[][] answers =
        [
            page,
            ProcessingFixture.File("plain.png"),
            RenditionFrame.Write(right with { Main = page }),
            RenditionFrame.Write(right with { Thumbnail = ProcessingFixture.File("plain.png") }),
            RenditionFrame.Write(right with { Height = right.Height + 1 }),

            // Beyond the budget of the kind: refused by the length alone, before anything is read.
            new byte[ProcessingLimits.MaxRenditionBytes(ImageKind.News) + 1],
        ];

        foreach (var answer in answers)
        {
            await AssertRefusedAsync(ProcessingFixture.Client((_, _) => Task.FromResult(Answer(answer))), ProcessingErrors.UnavailableCode, ErrorType.Unavailable);
        }
    }

    [Fact]
    public async Task The_refusals_of_the_service_are_those_of_the_cabinets_own_encoder()
    {
        await AssertRefusedAsync(Refusing(HttpStatusCode.ServiceUnavailable, ProcessingOutcomes.Busy), "image_busy", ErrorType.Unavailable);
        await AssertRefusedAsync(Refusing(HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.TooComplex), "image_too_complex", ErrorType.Validation);
        Assert.Null(await ProcessAsync(Refusing(HttpStatusCode.UnprocessableEntity, ProcessingOutcomes.NotAnImage)));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, null)]
    [InlineData(HttpStatusCode.InternalServerError, ProcessingOutcomes.Busy)]
    [InlineData(HttpStatusCode.ServiceUnavailable, null)]
    [InlineData(HttpStatusCode.UnprocessableEntity, "anything")]
    [InlineData(HttpStatusCode.Redirect, null)]
    public async Task An_answer_the_protocol_does_not_know_is_a_service_that_does_not_work(HttpStatusCode status, string? outcome)
        => await AssertRefusedAsync(Refusing(status, outcome), ProcessingErrors.UnavailableCode, ErrorType.Unavailable);

    [Fact]
    public async Task A_service_that_is_down_or_silent_is_told_as_such_and_never_as_a_bad_image()
    {
        await AssertRefusedAsync(ProcessingFixture.Client((_, _) => throw new HttpRequestException("refused")), ProcessingErrors.UnavailableCode, ErrorType.Unavailable);
        await AssertRefusedAsync(
            ProcessingFixture.Client(
                async (_, token) =>
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, token);
                    return Answer([]);
                },
                timeoutSeconds: 1),
            ProcessingErrors.UnavailableCode,
            ErrorType.Unavailable);
    }

    [Fact]
    public async Task A_person_who_gives_up_is_no_failure_of_the_service()
    {
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var client = ProcessingFixture.Client(async (_, token) =>
        {
            await gone.CancelAsync();
            token.ThrowIfCancellationRequested();
            return Answer([]);
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ProcessingFixture.Processor(client).ProcessAsync(new MemoryStream([1, 2]), 2, MediaPurpose.News, null, gone.Token));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task An_upload_of_another_length_than_declared_is_no_image(int difference)
    {
        var upload = ProcessingFixture.File("plain.png");
        var isAsked = false;
        var client = ProcessingFixture.Client((_, _) =>
        {
            isAsked = true;
            return Task.FromResult(Answer([1]));
        });

        Assert.Null(await ProcessingFixture.Processor(client).ProcessAsync(new MemoryStream(upload), upload.Length + difference, MediaPurpose.Chat, null, Token));
        Assert.False(isAsked);
    }

    [Theory]
    [InlineData("truncated.png")]
    [InlineData("page.png")]
    [InlineData("order.docx")]
    public async Task Without_a_service_damaged_files_are_no_images(string file)
    {
        using var processor = new VipsImageProcessor(Options.Create(new ImageProcessingOptions()), NullLogger<VipsImageProcessor>.Instance);
        var upload = ProcessingFixture.File(file);

        Assert.Null(await processor.ProcessAsync(new MemoryStream(upload), upload.Length, MediaPurpose.News, null, Token));
    }

    [Fact]
    public async Task Without_a_service_a_picture_of_too_many_pixels_is_refused_by_its_header()
    {
        using var processor = new VipsImageProcessor(Options.Create(new ImageProcessingOptions()), NullLogger<VipsImageProcessor>.Instance);
        var upload = ProcessingFixture.File("oversized.png");

        var refusal = await Assert.ThrowsAsync<ImageProcessingException>(() => processor.ProcessAsync(new MemoryStream(upload), upload.Length, MediaPurpose.News, null, Token));
        Assert.Equal("image_too_complex", refusal.ToError().Code);
    }

    /// <summary>
    /// A service that answers with content.
    /// </summary>
    /// <param name="content">The content.</param>
    /// <returns>The answer.</returns>
    private static HttpResponseMessage Answer(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    /// <summary>
    /// A client of a service that refuses.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <param name="outcome">The reason it names.</param>
    /// <returns>The client.</returns>
    private static ProcessingClient Refusing(HttpStatusCode status, string? outcome)
        => ProcessingFixture.Client((_, _) =>
        {
            var response = new HttpResponseMessage(status);
            if (outcome is not null)
            {
                response.Headers.Add(ProcessingHeaders.Outcome, outcome);
            }

            return Task.FromResult(response);
        });

    /// <summary>
    /// Sends an image.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>The image, if there is one.</returns>
    private static async Task<ProcessedImage?> ProcessAsync(ProcessingClient client)
    {
        var upload = ProcessingFixture.File("plain.png");
        return await ProcessingFixture.Processor(client).ProcessAsync(new MemoryStream(upload), upload.Length, MediaPurpose.News, null, Token);
    }

    /// <summary>
    /// Asserts how an image is refused.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="code">The error code.</param>
    /// <param name="type">The type of the error.</param>
    /// <returns>A task.</returns>
    private static async Task AssertRefusedAsync(ProcessingClient client, string code, ErrorType type)
    {
        var error = (await Assert.ThrowsAsync<ImageProcessingException>(() => ProcessAsync(client))).ToError();
        Assert.Equal((code, type), (error.Code, error.Type));
    }
}
