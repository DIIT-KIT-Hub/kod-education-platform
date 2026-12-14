using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Signing.Endpoints;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Identity.SignIn;

namespace ODC.UnitTests.Modules.Documents;

/// <summary>
/// The lane of the signing relay (review R3-X03): the exchanges the whole server holds in memory at once are bounded by
/// <c>Signing:ProxyConcurrentRequests</c>, a request that gets no turn within the wait is refused, and a turn is given
/// back once. Review R4-Y02 (= R3-Y01): one person holds at most <c>Signing:ProxyConcurrentRequestsPerPerson</c> turns and
/// is refused at once beyond it while another person still gets one, the busiest person is known for the log, an answer
/// a browser does not read within <c>Signing:ProxyWriteTimeoutSeconds</c> ends the connection and gives the turn back,
/// and an answer to a <c>GET</c> is smaller. The relay's 503 <c>relay_busy</c> is in the integration tests
/// (<c>SigningProxyTests</c>).
/// </summary>
public sealed class RelayLaneTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task No_more_exchanges_than_the_turns_are_under_way_and_a_late_one_is_refused_after_its_wait()
    {
        using var lane = new RelayLane(2, 2, TimeSpan.FromMilliseconds(200));
        var first = (await lane.EnterAsync("a", Token)).Turn;
        var second = (await lane.EnterAsync("b", Token)).Turn;
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(0, lane.Free);

        // It waits for a turn (review R7-Y04: told by the task still running, not by a clock), then is refused.
        var entering = lane.EnterAsync("c", Token);
        Assert.False(entering.IsCompleted);
        var late = await entering;
        Assert.Null(late.Turn);
        Assert.False(late.OverShare);
        Assert.Equal(0, lane.HeldBy("c"));

        // A request waiting for a turn takes the one given back; a turn given back twice frees one place only.
        var waiting = lane.EnterAsync("c", Token);
        first.Dispose();
        first.Dispose();
        using var third = (await waiting).Turn;
        Assert.NotNull(third);
        Assert.Equal(0, lane.Free);
        Assert.Equal(0, lane.HeldBy("a"));

        second.Dispose();
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public async Task One_person_holds_no_more_than_their_share_and_another_person_still_gets_a_turn()
    {
        // Review R4-Y02: one account's slow exchanges held every turn, so nobody else could sign.
        using var lane = new RelayLane(4, 2, TimeSpan.FromSeconds(30));
        using var first = (await lane.EnterAsync("greedy", Token)).Turn;
        using var second = (await lane.EnterAsync("greedy", Token)).Turn;
        Assert.NotNull(first);
        Assert.NotNull(second);

        // Beyond the share: refused at once, never queued (the wait above is long) — the answer is there when the call
        // returns (review R7-Y04: no clock, which a loaded machine slows down).
        var entering = lane.EnterAsync("greedy", Token);
        Assert.True(entering.IsCompleted);
        var third = await entering;
        Assert.Null(third.Turn);
        Assert.True(third.OverShare);
        Assert.Equal(2, lane.HeldBy("greedy"));
        Assert.Equal(2, lane.Free);

        // Another person is served meanwhile, and the busiest person is known.
        using var other = (await lane.EnterAsync("other", Token)).Turn;
        Assert.NotNull(other);
        Assert.Equal(("greedy", 2), lane.Busiest());

        // A turn given back frees the person's share.
        second.Dispose();
        using var again = (await lane.EnterAsync("greedy", Token)).Turn;
        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_request_cancelled_while_it_waits_gives_its_place_in_the_share_back()
    {
        using var lane = new RelayLane(1, 2, TimeSpan.FromSeconds(30));
        using var held = (await lane.EnterAsync("a", Token)).Turn;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = lane.EnterAsync("b", cancel.Token);
        Assert.Equal(1, lane.HeldBy("b"));

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(0, lane.HeldBy("b"));
        Assert.Equal(("a", 1), lane.Busiest());
    }

    [Fact]
    public void The_lane_takes_its_size_and_share_from_the_settings_and_waits_briefly()
    {
        using var lane = new RelayLane(Options.Create(new SigningOptions { ProxyConcurrentRequests = 3 }));

        Assert.Equal(3, lane.Free);
        Assert.Equal(16, new SigningOptions().ProxyConcurrentRequests);
        Assert.Equal(4, new SigningOptions().ProxyConcurrentRequestsPerPerson);
        Assert.Equal(30, new SigningOptions().ProxyWriteTimeoutSeconds);
        Assert.Equal(TimeSpan.FromSeconds(30), EuSignProxyEndpoint.WriteTimeout(new SigningOptions()));
        Assert.Equal(TimeSpan.FromSeconds(5), RelayLane.Wait);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(4, true)]
    [InlineData(256, true)]
    [InlineData(257, false)]
    public void The_number_of_exchanges_at_once_is_validated(int value, bool valid)
    {
        var options = new SigningOptions { ProxyConcurrentRequests = value };

        Assert.Equal(valid, IsValid(options));
    }

    [Theory]
    [InlineData(0, 16, false)]
    [InlineData(1, 16, true)]
    [InlineData(16, 16, true)]
    [InlineData(17, 16, false)]
    [InlineData(4, 1, false)]
    [InlineData(257, 256, false)]
    public void The_share_of_a_person_is_validated_and_never_above_the_lane(int share, int turns, bool valid)
    {
        var options = new SigningOptions { ProxyConcurrentRequests = turns, ProxyConcurrentRequestsPerPerson = share };

        Assert.Equal(valid, IsValid(options));
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void The_write_deadline_is_validated(int seconds, bool valid)
    {
        var options = new SigningOptions { ProxyWriteTimeoutSeconds = seconds };

        Assert.Equal(valid, IsValid(options));
    }

    [Fact]
    public async Task A_browser_that_does_not_read_the_answer_loses_its_connection_and_gives_the_turn_back()
    {
        // Review R4-Y02: the answer was written without a deadline, so a browser reading it slowly kept the turn (and the
        // answer in memory) for as long as it liked.
        using var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var (context, aborted) = Request(HttpMethods.Get, new StallingStream());

        var relay = EuSignProxyEndpoint.RelayAsync(
            context,
            new Uri("http://ca.example.com/certificate.cer"),
            string.Empty,
            new SigningOptions(),
            new AnsweringFactory(new byte[64 * 1024]),
            lane,
            TimeSpan.FromMilliseconds(300),
            NullLogger.Instance);

        Assert.IsType<EmptyHttpResult>(await relay.WaitAsync(TimeSpan.FromSeconds(30), Token));
        Assert.True(aborted.Aborted);
        Assert.Equal(1, lane.Free);
        Assert.Null(lane.Busiest());
    }

    [Fact]
    public async Task An_answer_to_a_lookup_is_smaller_than_one_to_a_protocol_message()
    {
        // Review R4-Y02: a GET (a certificate or a revocation list) is passed on up to 10 MB, a POST up to 20 MB.
        using var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var answer = new byte[10_000_001];

        var (lookup, _) = Request(HttpMethods.Get, new MemoryStream());
        var refused = await EuSignProxyEndpoint.RelayAsync(lookup, new Uri("http://ca.example.com/full.crl"), string.Empty, new SigningOptions(), new AnsweringFactory(answer), lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
        Assert.Equal(StatusCodes.Status502BadGateway, Assert.IsType<StatusCodeHttpResult>(refused).StatusCode);

        var body = new MemoryStream();
        var (protocol, _) = Request(HttpMethods.Post, body);
        protocol.Request.Body = new MemoryStream("AAAA"u8.ToArray());
        var passed = await EuSignProxyEndpoint.RelayAsync(protocol, new Uri("http://ca.example.com/services/tsp/"), "application/timestamp-query", new SigningOptions(), new AnsweringFactory(answer), lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
        Assert.IsType<EmptyHttpResult>(passed);
        Assert.Equal(Convert.ToBase64String(answer).Length, body.Length);
        Assert.Equal(1, lane.Free);
    }

    /// <summary>
    /// Validates settings like the start does.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>Whether they are valid.</returns>
    private static bool IsValid(SigningOptions options)
        => Validator.TryValidateObject(options, new ValidationContext(options), [], validateAllProperties: true);

    /// <summary>
    /// A request of a signed-in person to the relay, its answer written into a stream.
    /// </summary>
    /// <param name="method">The method.</param>
    /// <param name="body">Where the answer is written.</param>
    /// <returns>The context and the record of an ended connection.</returns>
    private static (DefaultHttpContext Context, RecordingLifetime Lifetime) Request(string method, Stream body)
    {
        var lifetime = new RecordingLifetime();
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Subject, Guid.NewGuid().ToString())], "Test")),
        };
        context.Features.Set<IHttpRequestLifetimeFeature>(lifetime);
        context.Request.Method = method;
        context.Response.Body = body;
        return (context, lifetime);
    }

    /// <summary>
    /// Records whether the connection was ended.
    /// </summary>
    private sealed class RecordingLifetime : IHttpRequestLifetimeFeature
    {
        /// <inheritdoc />
        public CancellationToken RequestAborted { get; set; } = CancellationToken.None;

        /// <summary>
        /// Gets a value indicating whether the connection was ended.
        /// </summary>
        public bool Aborted { get; private set; }

        /// <inheritdoc />
        public void Abort() => Aborted = true;
    }

    /// <summary>
    /// A browser that reads nothing: every write waits until it is cancelled.
    /// </summary>
    private sealed class StallingStream : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => false;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => true;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
            => await Task.Delay(Timeout.Infinite, cancellationToken);
    }

    /// <summary>
    /// HTTP clients whose provider answers the same bytes to every request.
    /// </summary>
    /// <param name="answer">The answer.</param>
    private sealed class AnsweringFactory(byte[] answer) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(new Answering(answer));

        /// <summary>
        /// Answers the bytes.
        /// </summary>
        /// <param name="answer">The answer.</param>
        private sealed class Answering(byte[] answer) : HttpMessageHandler
        {
            /// <inheritdoc />
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
                => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(answer) });
        }
    }
}
