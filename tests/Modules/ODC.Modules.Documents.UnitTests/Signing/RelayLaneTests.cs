using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Services;
using ODC.Platform.Infrastructure.Identity.SignIn;

namespace ODC.Modules.Documents.UnitTests.Signing;

/// <summary>
/// The lane of the signing relay (review R3-X03): the exchanges the whole server holds in memory at once are bounded by
/// <c>Signing:ProxyConcurrentRequests</c>, a request that gets no turn within the wait is refused, and a turn is given
/// back once. Review R4-Y02 (= R3-Y01): one person holds at most <c>Signing:ProxyConcurrentRequestsPerPerson</c> turns and
/// is refused at once beyond it while another person still gets one, and all people together at most
/// <c>Signing:ProxyExtraRequests</c> turns beyond their first one each, the busiest person is known for the log, an answer
/// a browser does not read within <c>Signing:ProxyWriteTimeoutSeconds</c> ends the connection and gives the turn back,
/// and an answer to a <c>GET</c> is smaller. Review R4-Z01: a body is read before the request takes a turn, within
/// <c>Signing:ProxyReadTimeoutSeconds</c>, its place counted in the person's share, and all bodies within the memory of
/// the lane; review R4-Z04: the refusals are logged once a minute with their number. The relay's 503 <c>relay_busy</c> is in the integration tests
/// (<c>SigningProxyTests</c>).
/// </summary>
public sealed class RelayLaneTests
{
    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    /// Gets the address of a provider.
    /// </summary>
    private static Uri Provider { get; } = new("http://ca.example.com/services/ocsp/");

    [Fact]
    public async Task No_more_exchanges_than_the_turns_are_under_way_and_a_late_one_is_refused_after_its_wait()
    {
        var lane = new RelayLane(2, 2, TimeSpan.FromMilliseconds(200));
        var first = (await EnterAsync(lane, "a", Token)).Turn;
        var second = (await EnterAsync(lane, "b", Token)).Turn;
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(0, lane.Free);

        // It waits for a turn (review R7-Y04: told by the task still running, not by a clock), then is refused.
        var entering = EnterAsync(lane, "c", Token);
        Assert.False(entering.IsCompleted);
        var late = await entering;
        Assert.Null(late.Turn);
        Assert.False(late.OverShare);
        Assert.Equal(0, lane.HeldBy("c"));

        // A request waiting for a turn takes the one given back; a turn given back twice frees one place only.
        var waiting = EnterAsync(lane, "c", Token);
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
        var lane = new RelayLane(4, 2, TimeSpan.FromSeconds(30));
        using var first = (await EnterAsync(lane, "greedy", Token)).Turn;
        using var second = (await EnterAsync(lane, "greedy", Token)).Turn;
        Assert.NotNull(first);
        Assert.NotNull(second);

        // Beyond the share: refused at once, never queued (the wait above is long) — the answer is there when the call
        // returns (review R7-Y04: no clock, which a loaded machine slows down).
        var entering = EnterAsync(lane, "greedy", Token);
        Assert.True(entering.IsCompleted);
        var third = await entering;
        Assert.Null(third.Turn);
        Assert.True(third.OverShare);
        Assert.Equal(2, lane.HeldBy("greedy"));
        Assert.Equal(2, lane.Free);

        // Another person is served meanwhile, and the busiest person is known.
        using var other = (await EnterAsync(lane, "other", Token)).Turn;
        Assert.NotNull(other);
        Assert.Equal(("greedy", 2), lane.Busiest());

        // A turn given back frees the person's share.
        second.Dispose();
        using var again = (await EnterAsync(lane, "greedy", Token)).Turn;
        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_few_people_with_whole_shares_leave_turns_to_everybody_else()
    {
        // Review R4-Y02: four accounts with a slow provider, each within its share of four, held all sixteen turns. With
        // the default settings the turns beyond people's first ones are at most a quarter, so twelve people are needed.
        var lane = new RelayLane(Options.Create(new SigningOptions()), TimeProvider.System);
        List<Task<(RelayLane.Place? Turn, bool OverShare)>> greedy = [];
        foreach (var person in new[] { "a", "b", "c", "d" })
        {
            greedy.AddRange(Enumerable.Range(0, 4).Select(_ => EnterAsync(lane, person, Token)));
        }

        // Four first turns and the four extra ones; the others wait though eight turns are free.
        Assert.Equal(8, greedy.Count(static t => t.IsCompleted));
        Assert.Equal(8, lane.Free);

        // Eight more people are served at once.
        for (var index = 0; index < 8; index++)
        {
            var other = EnterAsync(lane, $"other{index}", Token);
            Assert.True(other.IsCompleted);
            Assert.NotNull((await other).Turn);
        }

        Assert.Equal(0, lane.Free);
        foreach (var entering in greedy)
        {
            (await entering).Turn?.Dispose();
        }

        Assert.Equal(8, lane.Free);
    }

    [Fact]
    public async Task A_turn_given_back_goes_to_a_person_without_one_before_anybodys_second()
    {
        var lane = new RelayLane(2, 2, TimeSpan.FromSeconds(30), extra: 1);
        var first = (await EnterAsync(lane, "greedy", Token)).Turn!;
        var second = (await EnterAsync(lane, "other", Token)).Turn!;
        var further = EnterAsync(lane, "greedy", Token);
        var later = EnterAsync(lane, "late", Token);

        // The one who came later holds none yet, so the turn is theirs.
        second.Dispose();
        using var late = (await later).Turn;
        Assert.NotNull(late);
        Assert.False(further.IsCompleted);

        // The person's own turn given back serves their waiting request.
        first.Dispose();
        var served = (await further).Turn;
        Assert.NotNull(served);
        Assert.Equal((0, 1), (lane.Free, lane.HeldBy("greedy")));
        served.Dispose();
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public async Task A_person_gets_no_second_turn_while_the_extra_ones_are_taken()
    {
        var lane = new RelayLane(4, 4, TimeSpan.FromMilliseconds(200), extra: 1);
        using var first = (await EnterAsync(lane, "a", Token)).Turn;
        using var extra = (await EnterAsync(lane, "a", Token)).Turn;
        Assert.NotNull(extra);

        var refused = await EnterAsync(lane, "a", Token);
        Assert.Null(refused.Turn);
        Assert.False(refused.OverShare);
        Assert.Equal((2, 2), (lane.Free, lane.HeldBy("a")));

        // With one given back the next one is served again.
        extra.Dispose();
        using var again = (await EnterAsync(lane, "a", Token)).Turn;
        Assert.NotNull(again);
    }

    [Fact]
    public async Task A_request_cancelled_while_it_waits_gives_its_place_in_the_share_back()
    {
        var lane = new RelayLane(1, 2, TimeSpan.FromSeconds(30));
        using var held = (await EnterAsync(lane, "a", Token)).Turn;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var waiting = EnterAsync(lane, "b", cancel.Token);
        Assert.Equal(1, lane.HeldBy("b"));

        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.Equal(0, lane.HeldBy("b"));
        Assert.Equal(("a", 1), lane.Busiest());

        // It left the line: the turn given back is free.
        held!.Dispose();
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public void The_lane_takes_its_size_and_share_from_the_settings_and_waits_briefly()
    {
        var lane = new RelayLane(Options.Create(new SigningOptions { ProxyConcurrentRequests = 3 }), TimeProvider.System);

        Assert.Equal(3, lane.Free);
        Assert.Equal(16, new SigningOptions().ProxyConcurrentRequests);
        Assert.Equal(4, new SigningOptions().ProxyConcurrentRequestsPerPerson);
        Assert.Equal(30, new SigningOptions().ProxyWriteTimeoutSeconds);
        Assert.Equal(TimeSpan.FromSeconds(30), EuSignRelay.WriteTimeout(new SigningOptions()));
        Assert.Equal(TimeSpan.FromSeconds(30), EuSignRelay.ReadTimeout(new SigningOptions()));
        Assert.Equal(3L * RelayLane.BodyMemoryPerTurn, lane.MaxBodyMemory);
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

    /// <summary>
    /// The visitors' share of their own lane is a setting too (review R6-E03).
    /// </summary>
    /// <param name="share">The places of one address.</param>
    /// <param name="turns">The lane.</param>
    /// <param name="valid">Whether the start takes them.</param>
    [Theory]
    [InlineData(4, 8, true)]
    [InlineData(8, 8, true)]
    [InlineData(9, 8, false)]
    public void The_share_of_a_visitors_address_is_validated_and_never_above_their_lane(int share, int turns, bool valid)
    {
        var options = new SigningOptions { PublicTool = new PublicSigningOptions { ConcurrentRequests = turns, ConcurrentRequestsPerAddress = share } };

        Assert.Equal(valid, IsValid(options));
    }

    [Theory]
    [InlineData(null, 1, true)]
    [InlineData(0, 1, true)]
    [InlineData(1, 1, false)]
    [InlineData(-1, 16, false)]
    [InlineData(15, 16, true)]
    [InlineData(16, 16, false)]
    public void The_turns_beyond_peoples_first_ones_are_validated_and_below_the_lane(int? extra, int turns, bool valid)
    {
        var options = new SigningOptions { ProxyConcurrentRequests = turns, ProxyConcurrentRequestsPerPerson = 1, ProxyExtraRequests = extra };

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

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(300, true)]
    [InlineData(301, false)]
    public void The_read_deadline_is_validated(int seconds, bool valid)
    {
        var options = new SigningOptions { ProxyReadTimeoutSeconds = seconds };

        Assert.Equal(valid, IsValid(options));
    }

    [Fact]
    public async Task A_body_sent_slowly_holds_no_turn_and_is_refused_at_its_deadline()
    {
        // Review R4-Z01: the body was read while the request held a turn, with no deadline, so a few accounts trickling
        // bodies kept everyone from signing. Here the only turn stays free while the body is awaited.
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var (context, _) = Request(HttpMethods.Post, new MemoryStream());
        context.Request.Body = new StallingStream();
        var provider = new AnsweringFactory([1]);

        var relay = EuSignRelay.RelayAsync(context, Provider, "application/ocsp-request", new SigningOptions { ProxyReadTimeoutSeconds = 1 }, provider, lane, TimeSpan.FromSeconds(30), NullLogger.Instance);

        Assert.False(relay.IsCompleted);
        Assert.Equal(1, lane.Free);
        Assert.Equal(1, lane.HeldBy(EuSignRelay.PersonOf(context)));

        // The body being read counts in the person's share; another person is served meanwhile.
        var (second, _) = Request(HttpMethods.Post, new MemoryStream());
        second.User = context.User;
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, StatusOf(await EuSignRelay.RelayAsync(second, Provider, string.Empty, new SigningOptions(), provider, lane, TimeSpan.FromSeconds(30), NullLogger.Instance)));
        var (other, _) = Request(HttpMethods.Post, new MemoryStream());
        other.Request.Body = new MemoryStream("AAAA"u8.ToArray());
        Assert.IsType<EmptyHttpResult>(await EuSignRelay.RelayAsync(other, Provider, string.Empty, new SigningOptions(), provider, lane, TimeSpan.FromSeconds(30), NullLogger.Instance));

        Assert.Equal(StatusCodes.Status408RequestTimeout, StatusOf(await relay.WaitAsync(TimeSpan.FromSeconds(30), Token)));
        Assert.Equal(1, provider.Requests);
        Assert.Null(lane.Busiest());
    }

    [Fact]
    public async Task A_browser_that_leaves_while_it_sends_its_body_gives_the_place_back()
    {
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        using var leaving = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var (context, lifetime) = Request(HttpMethods.Post, new MemoryStream());
        lifetime.RequestAborted = leaving.Token;
        context.Request.Body = new StallingStream();
        var relay = EuSignRelay.RelayAsync(context, Provider, string.Empty, new SigningOptions(), new AnsweringFactory([1]), lane, TimeSpan.FromSeconds(30), NullLogger.Instance);

        await leaving.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => relay);
        Assert.Null(lane.Busiest());
    }

    [Fact]
    public async Task The_bodies_of_all_requests_share_one_memory_and_a_small_message_always_fits()
    {
        // Review R4-Z01: bodies read before a turn would otherwise hold as much memory as there are people sending them.
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var provider = new AnsweringFactory([1]);
        using (var large = lane.Join("large"))
        {
            Assert.NotNull(large);
            Assert.True(large.TryHold((int)lane.MaxBodyMemory));
            Assert.False(large.TryHold(1));

            Assert.Equal(StatusCodes.Status503ServiceUnavailable, StatusOf(await PostAsync(new string('A', 4 * RelayBody.BlockSize))));
            Assert.Equal(0, provider.Requests);
            Assert.IsType<EmptyHttpResult>(await PostAsync("AAAA"));
        }

        // Given back with the place.
        Assert.IsType<EmptyHttpResult>(await PostAsync(new string('A', 4 * RelayBody.BlockSize)));
        Assert.Equal(3 * RelayBody.BlockSize, provider.Sent);
        using var whole = lane.Join("whole");
        Assert.True(whole!.TryHold((int)lane.MaxBodyMemory));

        async Task<IResult> PostAsync(string body)
        {
            var (context, _) = Request(HttpMethods.Post, new MemoryStream());
            context.Request.Body = new MemoryStream(Encoding.ASCII.GetBytes(body));
            return await EuSignRelay.RelayAsync(context, Provider, string.Empty, new SigningOptions(), provider, lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
        }
    }

    [Fact]
    public async Task A_body_over_the_limit_is_refused_and_one_at_the_limit_is_sent_whole()
    {
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var provider = new AnsweringFactory([1]);
        foreach (var (length, status) in new[] { (10_000_000, StatusCodes.Status200OK), (10_000_004, StatusCodes.Status413PayloadTooLarge) })
        {
            var (context, _) = Request(HttpMethods.Post, new MemoryStream());
            context.Request.Body = new MemoryStream(Encoding.ASCII.GetBytes(new string('A', length)));
            var result = await EuSignRelay.RelayAsync(context, Provider, string.Empty, new SigningOptions(), provider, lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
            Assert.Equal(status, result is EmptyHttpResult ? StatusCodes.Status200OK : StatusOf(result));
        }

        Assert.Equal((1, 7_500_000L), (provider.Requests, provider.Sent));
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public async Task Refusals_are_logged_once_a_minute_with_their_number()
    {
        // Review R4-Z04: a busy lane wrote a warning for every refused request, some hundreds a minute.
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 9, 0, 0, TimeSpan.Zero));
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200), clock);
        var log = new RecordingLogger<RelayLaneTests>();
        var (context, _) = Request(HttpMethods.Get, new MemoryStream());
        using var held = lane.Join(EuSignRelay.PersonOf(context));
        for (var refused = 0; refused < 5; refused++)
        {
            await RefusedAsync();
        }

        Assert.Single(log.Messages);
        clock.Advance(RelayLane.RefusalLogInterval);
        await RefusedAsync();
        Assert.Equal(2, log.Messages.Count);

        // Each kind has a count of its own: the line names the refusals since the one before.
        Assert.Equal(1, lane.CountRefusal(RelayRefusal.Busy));
        Assert.Null(lane.CountRefusal(RelayRefusal.Busy));
        Assert.Null(lane.CountRefusal(RelayRefusal.Busy));
        clock.Advance(RelayLane.RefusalLogInterval);
        Assert.Equal(3, lane.CountRefusal(RelayRefusal.Busy));

        async Task RefusedAsync() => Assert.Equal(
            StatusCodes.Status503ServiceUnavailable,
            StatusOf(await EuSignRelay.RelayAsync(context, Provider, string.Empty, new SigningOptions(), new AnsweringFactory([1]), lane, TimeSpan.FromSeconds(30), log)));
    }

    [Fact]
    public async Task A_browser_that_does_not_read_the_answer_loses_its_connection_and_gives_the_turn_back()
    {
        // Review R4-Y02: the answer was written without a deadline, so a browser reading it slowly kept the turn (and the
        // answer in memory) for as long as it liked.
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var (context, aborted) = Request(HttpMethods.Get, new StallingStream());

        var relay = EuSignRelay.RelayAsync(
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
        var lane = new RelayLane(1, 1, TimeSpan.FromMilliseconds(200));
        var answer = new byte[10_000_001];

        var (lookup, _) = Request(HttpMethods.Get, new MemoryStream());
        var refused = await EuSignRelay.RelayAsync(lookup, new Uri("http://ca.example.com/full.crl"), string.Empty, new SigningOptions(), new AnsweringFactory(answer), lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
        Assert.Equal(StatusCodes.Status502BadGateway, Assert.IsType<StatusCodeHttpResult>(refused).StatusCode);

        var body = new MemoryStream();
        var (protocol, _) = Request(HttpMethods.Post, body);
        protocol.Request.Body = new MemoryStream("AAAA"u8.ToArray());
        var passed = await EuSignRelay.RelayAsync(protocol, new Uri("http://ca.example.com/services/tsp/"), "application/timestamp-query", new SigningOptions(), new AnsweringFactory(answer), lane, TimeSpan.FromSeconds(30), NullLogger.Instance);
        Assert.IsType<EmptyHttpResult>(passed);
        Assert.Equal(Convert.ToBase64String(answer).Length, body.Length);
        Assert.Equal(1, lane.Free);
    }

    [Fact]
    public void A_small_lane_of_visitors_starts_without_the_new_setting_r3_f02()
    {
        var options = new SigningOptions { PublicTool = new PublicSigningOptions { ConcurrentRequests = 2 } };

        Assert.True(IsValid(options));
    }

    /// <summary>
    /// Takes a turn as the relay does for a request without a body: a place in the lane, then a turn.
    /// </summary>
    /// <param name="lane">The lane.</param>
    /// <param name="person">The person's key.</param>
    /// <param name="cancellationToken">The browser's request.</param>
    /// <returns>The place with its turn, if it got one, and whether the person's share refused it.</returns>
    private static async Task<(RelayLane.Place? Turn, bool OverShare)> EnterAsync(RelayLane lane, string person, CancellationToken cancellationToken)
    {
        var place = lane.Join(person);
        if (place is null)
        {
            return (null, true);
        }

        var entered = false;
        try
        {
            entered = await place.EnterAsync(cancellationToken);
            return (entered ? place : null, false);
        }
        finally
        {
            if (!entered)
            {
                place.Dispose();
            }
        }
    }

    /// <summary>
    /// The status a result answers.
    /// </summary>
    /// <param name="result">The result.</param>
    /// <returns>The status.</returns>
    private static int? StatusOf(IResult result) => Assert.IsType<IStatusCodeHttpResult>(result, exactMatch: false).StatusCode;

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
    /// A browser that neither sends nor reads: every read and write waits until it is cancelled.
    /// </summary>
    private sealed class StallingStream : Stream
    {
        /// <inheritdoc />
        public override bool CanRead => true;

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
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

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
        /// <summary>
        /// Gets how many requests reached the provider.
        /// </summary>
        public int Requests { get; private set; }

        /// <summary>
        /// Gets the size of the last request's body.
        /// </summary>
        public long Sent { get; private set; }

        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(new Answering(this, answer));

        /// <summary>
        /// Answers the bytes.
        /// </summary>
        /// <param name="factory">Remembers the requests.</param>
        /// <param name="answer">The answer.</param>
        private sealed class Answering(AnsweringFactory factory, byte[] answer) : HttpMessageHandler
        {
            /// <inheritdoc />
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                factory.Requests++;
                factory.Sent = request.Content is null ? 0 : (await request.Content.ReadAsByteArrayAsync(cancellationToken)).Length;
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(answer) };
            }
        }
    }
}
