using System.Net;
using ODC.Processing.Core.Images;
using ODC.Processing.Core.Lanes;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Tests.Support;

namespace ODC.Processing.Tests.Images;

/// <summary>
/// Images encoded by the service: the same outcome as in the cabinet's own process, for good files and bad ones.
/// </summary>
public sealed class ImagesEndpointTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("plain.png")]
    [InlineData("rotated.jpg")]
    [InlineData("cmyk.jpg")]
    [InlineData("animated.gif")]
    [InlineData("polyglot.jpg")]
    [InlineData("oversized.png")]
    [InlineData("truncated.png")]
    [InlineData("page.png")]
    [InlineData("order.docx")]
    public async Task The_service_and_the_library_come_to_the_same(string file)
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        using var encoder = new ImageEncoder(new WorkLane(1, 0, TimeSpan.FromSeconds(5)), new WorkLane(1, 0, TimeSpan.FromSeconds(5)));
        var upload = RunningService.Fixture(file);
        var area = new ImageArea(0, 0, 0.5, 0.5);

        foreach (var kind in Enum.GetValues<ImageKind>())
        {
            var here = await encoder.EncodeAsync(new MemoryStream(upload), upload.Length, kind, area, Token);
            using var response = await RunningService.SendImageAsync(client, new ByteArrayContent(upload), ImageRequest.NameOf(kind), ImageRequest.Format(area));
            if (here.Image is { } expected)
            {
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                var there = RenditionFrame.Read(await response.Content.ReadAsByteArrayAsync(Token));
                Assert.NotNull(there);
                Assert.Equal((expected.Width, expected.Height), (there.Width, there.Height));
                Assert.True(RenditionCheck.Passes(kind, there));
                continue;
            }

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
            Assert.Equal(here.Verdict == ImageVerdict.TooManyPixels ? ProcessingOutcomes.TooComplex : ProcessingOutcomes.NotAnImage, RunningService.OutcomeOf(response));
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("banner", null)]
    [InlineData("NEWS", null)]
    [InlineData("news", "0,0,2,2")]
    [InlineData("news", "everything")]
    public async Task A_request_that_is_not_in_its_form_is_refused(string? kind, string? area)
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        using var response = await RunningService.SendImageAsync(client, new ByteArrayContent(RunningService.Fixture("plain.png")), kind, area);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task An_upload_without_a_length_or_beyond_the_limit_is_not_read()
    {
        await using var service = await RunningService.StartAsync();
        using var client = service.Allowed();
        using var unknown = await RunningService.SendImageAsync(client, new Endless(null));
        using var large = await RunningService.SendImageAsync(client, new Endless(ProcessingLimits.MaxImageBytes + 1));

        Assert.Equal(HttpStatusCode.LengthRequired, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
    }

    [Fact]
    public async Task A_full_lane_tells_when_to_come_back_and_another_lane_goes_on()
    {
        await using var service = await RunningService.StartAsync(static _ => ["--Images:Concurrent=1", "--Images:Waiting=0"]);
        using var client = service.Allowed();
        using var gone = CancellationTokenSource.CreateLinkedTokenSource(Token);

        // The connection is open before the held upload goes, and the upload is sent again while another had the only turn
        // as it came: refused itself, it would hold nothing.
        (await RunningService.SendImageAsync(client, new ByteArrayContent(RunningService.Fixture("plain.png")), "chat")).Dispose();
        var first = HoldAsync(client, gone.Token);
        while (await Task.WhenAny(first, Task.Delay(TimeSpan.FromMilliseconds(500), Token)) == first)
        {
            (await first).Dispose();
            first = HoldAsync(client, gone.Token);
        }

        var refused = await UntilBusyAsync(client);
        using var photo = await RunningService.SendImageAsync(client, new ByteArrayContent(RunningService.Fixture("plain.png")), "avatar");

        Assert.Equal(ProcessingOutcomes.Busy, RunningService.OutcomeOf(refused));
        Assert.NotNull(refused.Headers.RetryAfter?.Delta);
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        refused.Dispose();
        await gone.CancelAsync();
        await Assert.ThrowsAnyAsync<Exception>(() => first);
    }

    /// <summary>
    /// Sends an upload that says it has a thousand bytes and never sends them.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="cancellationToken">Ends the upload.</param>
    /// <returns>The answer, which comes only when the upload was refused.</returns>
    private static async Task<HttpResponseMessage> HoldAsync(HttpClient client, CancellationToken cancellationToken)
    {
        using var held = new HttpRequestMessage(HttpMethod.Post, ProcessingRoutes.Images)
        {
            Content = new Endless(1000),
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
        };
        held.Headers.Add(ProcessingHeaders.ImageKind, "chat");
        return await client.SendAsync(held, cancellationToken);
    }

    /// <summary>
    /// Sends images until one is refused.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>The refusal.</returns>
    private static async Task<HttpResponseMessage> UntilBusyAsync(HttpClient client)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var response = await RunningService.SendImageAsync(client, new ByteArrayContent(RunningService.Fixture("plain.png")), "chat");
            if (response.StatusCode == HttpStatusCode.ServiceUnavailable)
            {
                return response;
            }

            response.Dispose();
            await Task.Delay(50, Token);
        }

        throw new InvalidOperationException("The lane never filled.");
    }

    /// <summary>
    /// An upload that sends one byte and then nothing until it is stopped.
    /// </summary>
    /// <param name="claimed">The length it claims, if any.</param>
    private sealed class Endless(long? claimed) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            await stream.WriteAsync(new byte[1], cancellationToken);
            await stream.FlushAsync(cancellationToken);
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        }

        protected override bool TryComputeLength(out long length)
        {
            length = claimed ?? 0;
            return claimed is not null;
        }
    }
}
