using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Documents.Signing.Services;

namespace ODC.IntegrationTests.Modules.Documents;

#pragma warning disable xUnit1069 // The client of the tests passes the test's token with every request (ApiClient.SendAsync).

/// <summary>
/// The relay of the signing library (<c>/api/v1/eusign/proxy</c>) against fake servers of a certification authority
/// (<see cref="CaServers"/>): it passes the library's Base64 messages to a named provider host and back, and refuses what
/// another site or a forged address could make of it (no antiforgery token, another media type, address literals,
/// internal or unlisted names, other ports and schemes) before anything leaves the server; a server that fails, cannot
/// be reached, stalls or breaks off its answer, or answers too much, answers 502 / 504 within the exchange's deadline
/// (the host's <c>Signing:ProxyTimeoutSeconds</c> is 5).
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SigningProxyTests(OdcApplication app)
{
    /// <summary>
    /// The relay.
    /// </summary>
    private const string Relay = "/api/v1/eusign/proxy";

    /// <summary>
    /// The media type of the library's messages.
    /// </summary>
    private const string Base64 = "X-user/base64-data";

    /// <summary>
    /// The most a test may take, in milliseconds (review R7-Z03): a relay that never answers fails its test, not the whole run.
    /// </summary>
    private const int TimeLimit = 120_000;

    [Fact(Timeout = TimeLimit)]
    public async Task An_ocsp_request_goes_to_the_provider_and_its_answer_comes_back()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-ok/services/ocsp";

        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}{Path}", "application/ocsp-request"), Body("ocsp-request"u8.ToArray()));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Base64, response.Content.Headers.ContentType?.MediaType, ignoreCase: true);
        Assert.Equal("answer", Encoding.ASCII.GetString(Convert.FromBase64String(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))));
        var received = Assert.Single(app.CaServers.To(Path));
        Assert.Equal(HttpMethod.Post, received.Method);
        Assert.Equal("application/ocsp-request", received.ContentType);
        Assert.Equal("ocsp-request"u8.ToArray(), received.Body);
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_certificate_lookup_is_relayed_as_a_get_with_the_token()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-get/cmp";
        var address = Address($"https://{CaServers.Host}{Path}");

        using (var request = new HttpRequestMessage(HttpMethod.Get, address))
        {
            request.Headers.Add("X-CSRF-TOKEN", client.Context!.AntiforgeryToken);
            using var response = await client.Http.SendAsync(request, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        // The library reads through GET too, so a GET without the token is refused as well.
        using (var forged = await client.GetAsync(address))
        {
            Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);
        }

        var received = Assert.Single(app.CaServers.To(Path));
        Assert.Equal(HttpMethod.Get, received.Method);
        Assert.Empty(received.Body);
    }

    [Fact(Timeout = TimeLimit)]
    public async Task Nothing_the_rules_refuse_leaves_the_server()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        var before = app.CaServers.All().Count;
        var ocsp = Address($"http://{CaServers.Host}/services/ocsp/");

        // Without the antiforgery token another site could make the browser use the relay.
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, Body("x"u8.ToArray()), antiforgery: false));

        // A media type that only contains the library's one is not it; a body that is not Base64; a content type the
        // servers do not take.
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, Body("x"u8.ToArray(), Base64 + "-and-more")));
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, ocsp, new StringContent("not base64!", Encoding.ASCII, Base64)));
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/x", "text/html"), Body("x"u8.ToArray())));

        // Address literals, the machine itself, single-label and unlisted names, other ports and schemes, credentials.
        foreach (var address in new[]
        {
            "http://10.0.0.1/services/ocsp/",
            "http://127.0.0.1:80/",
            "http://[::1]/ocsp",
            "http://localhost/ocsp",
            "http://intranet/ocsp",
            "http://ca.example.org/services/ocsp/",
            $"http://{CaServers.Host}:8443/services/ocsp/",
            $"ftp://{CaServers.Host}/services/ocsp/",
            $"http://user:secret@{CaServers.Host}/services/ocsp/",
        })
        {
            await RefusedAsync(await client.SendAsync(HttpMethod.Post, Address(address), Body("x"u8.ToArray())));
        }

        Assert.Equal(before, app.CaServers.All().Count);
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_provider_that_fails_or_cannot_be_reached_is_a_gateway_error()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        try
        {
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);
            using (var failed = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-failed/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.BadGateway, failed.StatusCode);
            }

            app.CaServers.Answer = static _ => throw new HttpRequestException("No route to the provider.");
            using (var unreachable = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-down/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.GatewayTimeout, unreachable.StatusCode);
            }
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_message_of_several_megabytes_is_relayed_both_ways_intact()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-large/tsp";
        var sent = Bytes(4_000_000, 7);
        var answer = Bytes(5_000_000, 11);
        try
        {
            app.CaServers.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(answer) };

            using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}{Path}", "application/timestamp-query"), Body(sent));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(answer, Convert.FromBase64String(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
            Assert.Equal(sent, Assert.Single(app.CaServers.To(Path)).Body);
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact(Timeout = TimeLimit)]
    public async Task Base64_with_line_breaks_is_decoded_and_a_broken_message_leaves_nothing()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-lines/ocsp";
        var message = Bytes(200_000, 3);
        var wrapped = string.Join("\r\n", Convert.ToBase64String(message).Chunk(76).Select(static line => new string(line)));
        var content = new StringContent(wrapped, Encoding.ASCII);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(Base64);

        using (var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}{Path}", "application/ocsp-request"), content))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(message, Assert.Single(app.CaServers.To(Path)).Body);

        // A character outside the alphabet far into a large message is found while it is read: nothing is sent on.
        var broken = new StringContent(Convert.ToBase64String(Bytes(300_000, 5)).Insert(250_000, "!"), Encoding.ASCII);
        broken.Headers.ContentType = MediaTypeHeaderValue.Parse(Base64);
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-broken/ocsp", "application/ocsp-request"), broken));
        Assert.Empty(app.CaServers.To("/relay-broken/ocsp"));
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_message_over_the_limit_is_refused_before_anything_leaves()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        const string Path = "/relay-too-large/tsp";

        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}{Path}", "application/timestamp-query"), Body(Bytes(8_000_000, 1)));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(app.CaServers.To(Path));
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_provider_that_stalls_or_breaks_off_its_answer_is_a_gateway_error_within_the_deadline()
    {
        // Review R6-Q04: the headers came at once and the body was read with no deadline of its own, so a provider that
        // trickled it held the request and a connection for as long as it liked; and a failure after the first block had
        // been written still tried to answer 504. One deadline covers the whole exchange, and the answer is read whole
        // before a byte goes to the browser.
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        try
        {
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new FailingStream(100_000, stall: true)) };
            var watch = System.Diagnostics.Stopwatch.StartNew();
            using (var stalled = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-stalled/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.GatewayTimeout, stalled.StatusCode);
                Assert.NotEqual(Base64, stalled.Content.Headers.ContentType?.MediaType);
            }

            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), $"The relay waited {watch.Elapsed}.");

            // More than one block of the answer came before the provider broke off: still a clean gateway error, nothing of
            // the answer sent.
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new FailingStream(200_000, stall: false)) };
            using var broken = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-broken-off/tsp", "application/timestamp-query"), Body("x"u8.ToArray()));
            Assert.Equal(HttpStatusCode.GatewayTimeout, broken.StatusCode);
            Assert.NotEqual(Base64, broken.Content.Headers.ContentType?.MediaType);
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact(Timeout = TimeLimit)]
    public async Task An_answer_over_the_limit_is_a_gateway_error_with_or_without_a_length()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        try
        {
            // Declared too large: refused before a byte is sent.
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[21_000_000]) };
            using (var declared = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-huge/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.BadGateway, declared.StatusCode);
            }

            // Without a length (chunked) the answer outgrows the limit while it is read: nothing was sent yet (review R6-Q04),
            // so it is a gateway error too, never a shorter message.
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new EndlessStream(21_000_000)) };
            using (var chunked = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-endless/tsp", "application/timestamp-query"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.BadGateway, chunked.StatusCode);
            }
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_long_answer_without_a_length_is_relayed_whole()
    {
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        var answer = Bytes(3_000_001, 13);
        try
        {
            app.CaServers.Answer = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new ReadOnlyStream(answer)) };

            using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-chunked/tsp", "application/timestamp-query"), Body("x"u8.ToArray()));

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal(answer, Convert.FromBase64String(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)));
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_relay_whose_every_turn_stays_taken_answers_busy_before_anything_leaves()
    {
        // Review R3-X03: each exchange holds its body and the whole answer in memory (up to some 30 MB) and nothing
        // bounded how many ran at once. The server's lane (Signing:ProxyConcurrentRequests) does: a request that gets no
        // turn within its wait answers 503 relay_busy, and nothing is sent on.
        using var client = await app.Accounts.SignInAsync(Demo.Engineer);
        var lane = app.Services.GetRequiredService<RelayLane>();
        var taken = new List<IDisposable>();
        try
        {
            while (lane.Free > 0)
            {
                // Each turn by another person (review R4-Y02: one person holds only their share of the lane).
                var place = lane.Join(Guid.NewGuid().ToString())!;
                taken.Add(place);
                Assert.True(await place.EnterAsync(TestContext.Current.CancellationToken));
            }

            using (var busy = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-busy/ocsp", "application/ocsp-request"), Body("x"u8.ToArray())))
            {
                Assert.Equal(HttpStatusCode.ServiceUnavailable, busy.StatusCode);
                Assert.Contains("\"relay_busy\"", await busy.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
            }

            Assert.Empty(app.CaServers.To("/relay-busy/ocsp"));
        }
        finally
        {
            taken.ForEach(static turn => turn.Dispose());
        }

        // Once a turn is free the relay works again.
        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-free/ocsp", "application/ocsp-request"), Body("x"u8.ToArray()));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single(app.CaServers.To("/relay-free/ocsp"));
    }

    [Fact(Timeout = TimeLimit)]
    public async Task Anonymous_visitors_cannot_use_the_relay()
    {
        using var client = app.CreateApiClient();
        await client.RefreshContextAsync();

        using var response = await client.SendAsync(HttpMethod.Post, Address($"http://{CaServers.Host}/relay-anonymous/ocsp", "application/ocsp-request"), Body("x"u8.ToArray()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(app.CaServers.To("/relay-anonymous/ocsp"));
    }

    [Fact(Timeout = TimeLimit)]
    public async Task A_visitor_signs_a_file_of_their_own_through_a_relay_with_limits_of_its_own()
    {
        const string Visitors = "/api/v1/public-signing/eusign";
        using var client = app.CreateApiClient();
        await client.RefreshContextAsync();
        var address = Address($"http://{CaServers.Host}/relay-visitor/ocsp", "application/ocsp-request").Replace(Relay, $"{Visitors}/proxy", StringComparison.Ordinal);

        // The turns of the signed-in people are no turns of a visitor: with all of them taken the visitor still signs.
        var lane = app.Services.GetRequiredService<RelayLane>();
        var taken = new List<RelayLane.Place>();
        try
        {
            while (lane.Free > 0)
            {
                var place = lane.Join($"somebody-{taken.Count}")!;
                taken.Add(place);
                Assert.True(await place.EnterAsync(TestContext.Current.CancellationToken));
            }

            using var passed = await client.SendAsync(HttpMethod.Post, address, Body("x"u8.ToArray()));
            Assert.Equal(HttpStatusCode.OK, passed.StatusCode);
            Assert.Single(app.CaServers.To("/relay-visitor/ocsp"));
        }
        finally
        {
            taken.ForEach(static place => place.Dispose());
        }

        // The rules of the relay hold: a token of this site, the providers' servers alone, small messages.
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, address, Body("x"u8.ToArray()), antiforgery: false));
        await RefusedAsync(await client.SendAsync(HttpMethod.Post, address.Replace(Uri.EscapeDataString(CaServers.Host), "ca.example.org", StringComparison.Ordinal), Body("x"u8.ToArray())));
        using (var large = await client.SendAsync(HttpMethod.Post, address, Body(Bytes(VisitorRelay.MaxBodyLength, 3))))
        {
            Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        }

        try
        {
            app.CaServers.Answer = static _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[VisitorRelay.MaxAnswer + 1]) };
            using var tooMuch = await client.SendAsync(HttpMethod.Post, address, Body("x"u8.ToArray()));
            Assert.Equal(HttpStatusCode.BadGateway, tooMuch.StatusCode);
        }
        finally
        {
            app.CaServers.Answer = CaServers.Answers.Ok;
        }

        // The trust list is public; nothing else of the signing opens with it.
        using var providers = await client.GetAsync($"{Visitors}/providers");
        Assert.Equal(HttpStatusCode.OK, providers.StatusCode);
        Assert.NotNull(providers.Headers.ETag);
    }

    [Fact(Timeout = TimeLimit)]
    public async Task The_trust_list_is_served_to_signed_in_people_and_revalidated_by_its_version()
    {
        using var anonymous = app.CreateApiClient();
        using var refused = await anonymous.GetAsync("/api/v1/eusign/providers");
        Assert.Equal(HttpStatusCode.Unauthorized, refused.StatusCode);

        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        foreach (var (path, type) in new[] { ("/api/v1/eusign/providers", "application/json"), ("/api/v1/eusign/certificates", "application/x-pkcs7-certificates") })
        {
            using var first = await engineer.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, first.StatusCode);
            Assert.Equal(type, first.Content.Headers.ContentType?.MediaType);
            Assert.True(first.Headers.CacheControl is { Private: true, NoCache: true, NoStore: false }, first.Headers.CacheControl?.ToString());
            var body = await first.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            Assert.NotEmpty(body);
            var version = first.Headers.ETag;
            Assert.NotNull(version);

            // The tag is the SHA-256 of the very bytes served: the browser checks the list against it before it hands it
            // to the signing library (review R6-V02, shared/signing/trustList.ts).
            Assert.False(version.IsWeak);
            Assert.Equal($"\"{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(body))}\"", version.Tag);

            using var again = new HttpRequestMessage(HttpMethod.Get, path);
            again.Headers.IfNoneMatch.Add(version);
            using var unchanged = await engineer.Http.SendAsync(again, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotModified, unchanged.StatusCode);
        }
    }

    /// <summary>
    /// The relay's address for a destination.
    /// </summary>
    /// <param name="destination">The destination.</param>
    /// <param name="contentType">The content type for the destination, or null to let the relay infer it.</param>
    /// <returns>The path and query.</returns>
    private static string Address(string destination, string? contentType = null)
        => contentType is null
            ? $"{Relay}?address={Uri.EscapeDataString(destination)}"
            : $"{Relay}?address={Uri.EscapeDataString(destination)}&contentType={Uri.EscapeDataString(contentType)}";

    /// <summary>
    /// A body as the library sends it: Base64 text.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="mediaType">The media type it is sent with.</param>
    /// <returns>The body.</returns>
    private static StringContent Body(byte[] message, string mediaType)
    {
        var content = new StringContent(Convert.ToBase64String(message), Encoding.ASCII);
        content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        return content;
    }

    /// <summary>
    /// Deterministic bytes that no compression or repetition makes shorter.
    /// </summary>
    /// <param name="length">The length.</param>
    /// <param name="seed">The seed.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(int length, int seed)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    /// <summary>
    /// A body as the library sends it, for bytes.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <returns>The body.</returns>
    private static StringContent Body(byte[] message) => Body(message, Base64);

    /// <summary>
    /// Asserts that the relay refused a request.
    /// </summary>
    /// <param name="response">The response (disposed here).</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response)
    {
        using (response)
        {
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, $"{response.RequestMessage?.RequestUri}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        }
    }

    /// <summary>
    /// A stream of zeros without a length that cannot seek (so a body made of it is sent without a Content-Length).
    /// </summary>
    /// <param name="length">How many bytes it holds.</param>
    private sealed class EndlessStream(long length) : Stream
    {
        /// <summary>
        /// How many bytes were read.
        /// </summary>
        private long _read;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        public override int Read(Span<byte> buffer)
        {
            var count = (int)Math.Min(buffer.Length, length - _read);
            buffer[..count].Clear();
            _read += count;
            return count;
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// An answer's body that gives some bytes and then stalls until the reader gives up, or breaks off like a connection
    /// that was reset.
    /// </summary>
    /// <param name="before">How many bytes it gives first.</param>
    /// <param name="stall">Whether it then stalls (else it fails).</param>
    private sealed class FailingStream(int before, bool stall) : Stream
    {
        /// <summary>
        /// How many bytes were read.
        /// </summary>
        private int _read;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        /// <inheritdoc />
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_read < before)
            {
                var count = Math.Min(buffer.Length, before - _read);
                buffer.Span[..count].Fill(7);
                _read += count;
                return count;
            }

            if (!stall)
            {
                throw new IOException("The provider broke off its answer.");
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        /// <inheritdoc />
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>
    /// The bytes of an array as a stream that cannot seek.
    /// </summary>
    /// <param name="data">The bytes.</param>
    private sealed class ReadOnlyStream(byte[] data) : Stream
    {
        /// <summary>
        /// Where the next read starts.
        /// </summary>
        private int _at;

        /// <inheritdoc />
        public override bool CanRead => true;

        /// <inheritdoc />
        public override bool CanSeek => false;

        /// <inheritdoc />
        public override bool CanWrite => false;

        /// <inheritdoc />
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc />
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <inheritdoc />
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

        /// <inheritdoc />
        public override int Read(Span<byte> buffer)
        {
            // Short reads on purpose: the relay must not take one read for the whole answer.
            var count = Math.Min(Math.Min(buffer.Length, 10_000), data.Length - _at);
            data.AsSpan(_at, count).CopyTo(buffer);
            _at += count;
            return count;
        }

        /// <inheritdoc />
        public override void Flush()
        {
        }

        /// <inheritdoc />
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc />
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
