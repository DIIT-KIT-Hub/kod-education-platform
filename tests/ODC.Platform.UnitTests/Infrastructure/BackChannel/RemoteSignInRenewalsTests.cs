using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Platform.UnitTests.Infrastructure.BackChannel;

/// <summary>
/// The web process's side of the renewals: what it asks, what it takes for an answer, and that no answer never means that
/// somebody is signed out.
/// </summary>
public sealed class RemoteSignInRenewalsTests
{
    /// <summary>
    /// The browser of the tests.
    /// </summary>
    private static readonly SignInClient Browser = new("203.0.113.7", "Browser/1.0");

    /// <summary>
    /// The sign-in of the tests.
    /// </summary>
    private readonly Guid _signIn = Guid.CreateVersion7();

    /// <summary>
    /// The clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The log of the client.
    /// </summary>
    private readonly RecordingLogger<AuthServerClient> _log = new();

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_server_is_told_of_the_browser_and_its_answer_is_taken_whole()
    {
        var presented = NewToken(1);
        var rotated = NewToken(2);
        RenewalRequest? asked = null;
        var renewals = Renewals(async request =>
        {
            Assert.Equal(BackChannelRoutes.Renewals, request.RequestUri!.AbsolutePath);
            asked = JsonSerializer.Deserialize<RenewalRequest>(await request.Content!.ReadAsStringAsync(Token), BackChannelJson.Options);
            return Answer(Renewed(rotated));
        });

        var outcome = await renewals.RenewAsync(presented, null, Browser, Token);

        Assert.Equal(new RenewalRequest(presented, Browser.Address, Browser.UserAgent), asked);
        Assert.Equal("access", outcome.AccessToken);
        Assert.Equal(RefreshStatus.Refreshed, outcome.Result.Status);
        Assert.Equal(rotated, outcome.Result.Token);
        Assert.Equal(_signIn, outcome.Result.SignIn!.Id);
    }

    [Fact]
    public async Task A_lost_answer_is_asked_for_once_more_and_then_nobody_waits_for_a_while()
    {
        var calls = 0;
        var renewals = Renewals(_ =>
        {
            calls++;
            throw new HttpRequestException(HttpRequestError.ResponseEnded);
        });

        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        Assert.Equal(2, calls);

        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        Assert.Equal(2, calls);

        _clock.Advance(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task One_sign_in_that_takes_too_long_keeps_nobody_else_from_asking()
    {
        // Review R1-E03: a timeout of one renewal paused those of everybody.
        var slow = NewToken(1);
        var renewals = Renewals(async request =>
        {
            var asked = JsonSerializer.Deserialize<RenewalRequest>(await request.Content!.ReadAsStringAsync(Token), BackChannelJson.Options);
            return asked!.RefreshToken == slow ? throw new OperationCanceledException() : Answer(Renewed(NewToken(2)));
        });

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(slow, null, Browser, Token));
        }

        Assert.Equal(RefreshStatus.Refreshed, (await renewals.RenewAsync(NewToken(1), null, Browser, Token)).Result.Status);
    }

    [Fact]
    public async Task A_server_that_answers_nobody_in_time_is_left_alone_for_a_while()
    {
        // Review R1-E03: a server that hangs still keeps nobody waiting, once several people in a row waited in vain.
        var calls = 0;
        var renewals = Renewals(_ =>
        {
            calls++;
            throw new OperationCanceledException();
        });

        for (var i = 0; i < 4; i++)
        {
            await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(RefreshToken.Format(RefreshToken.NewKey(), Guid.CreateVersion7(), 1), null, Browser, Token));
        }

        // Three of them asked, twice each; the fourth was told at once.
        Assert.Equal(6, calls);
    }

    [Fact]
    public async Task A_connection_that_is_not_made_in_time_shows_the_server_silent_at_once()
    {
        var calls = 0;
        var renewals = Renewals(_ =>
        {
            calls++;
            throw new TaskCanceledException("The connection was not made in time.", new TimeoutException());
        });

        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));

        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task The_second_attempt_brings_the_token_the_first_one_made()
    {
        var calls = 0;
        var rotated = NewToken(2);
        var renewals = Renewals(_ => ++calls == 1 ? throw new HttpRequestException(HttpRequestError.ResponseEnded) : Task.FromResult(Answer(Renewed(rotated))));

        Assert.Equal(rotated, (await renewals.RenewAsync(NewToken(1), null, Browser, Token)).Result.Token);
        Assert.Equal(2, calls);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "")]
    [InlineData(HttpStatusCode.Forbidden, "")]
    [InlineData(HttpStatusCode.NotFound, "")]
    [InlineData(HttpStatusCode.OK, "")]
    [InlineData(HttpStatusCode.OK, "{}")]
    [InlineData(HttpStatusCode.OK, "null")]
    [InlineData(HttpStatusCode.OK, "<html></html>")]
    [InlineData(HttpStatusCode.OK, "{\"status\":\"Invalid\"}")]
    public async Task An_answer_that_is_none_signs_nobody_out_and_is_not_asked_for_again(HttpStatusCode status, string body)
    {
        var calls = 0;
        var renewals = Renewals(_ =>
        {
            calls++;
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, BackChannelJson.MediaType) });
        });

        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));

        // Once each: what fails for one sign-in keeps nobody else from asking.
        Assert.Equal(2, calls);
    }

    [Fact]
    public async Task An_answer_longer_than_allowed_is_none()
    {
        var renewals = Renewals(_ => Task.FromResult(Answer(Renewed(NewToken(2)) with { AccessToken = new string('a', BackChannelJson.MaxLength) })));

        await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
    }

    [Fact]
    public async Task An_answer_about_another_sign_in_signs_nobody_in()
    {
        var other = Guid.CreateVersion7();
        var answers = new Queue<RenewalResponse>(
        [
            Renewed(NewToken(2)) with { SignInId = other },
            Renewed(RefreshToken.Format(RefreshToken.NewKey(), other, 2)),
            Renewed(NewToken(2)) with { AccessToken = null },
            Renewed(NewToken(2)) with { UserId = null },
        ]);
        var renewals = Renewals(_ => Task.FromResult(Answer(answers.Dequeue())));

        while (answers.Count > 0)
        {
            await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(NewToken(1), null, Browser, Token));
        }
    }

    [Fact]
    public async Task Every_outcome_of_the_server_arrives_as_it_was()
    {
        var user = Guid.CreateVersion7();
        var signIn = new SignInContext(_signIn, _clock.GetUtcNow(), "mfa", IsPersistent: true);
        RenewalOutcome[] outcomes =
        [
            new(new RefreshResult(RefreshStatus.Invalid), null),
            new(new RefreshResult(RefreshStatus.Reused, user), null),
            new(new RefreshResult(RefreshStatus.Limited, user, RetryAfter: TimeSpan.FromSeconds(7)), null),
            new(new RefreshResult(RefreshStatus.ProofRequired, user, signIn, Generation: 4, NeedsDeviceProof: true), null),
            new(new RefreshResult(RefreshStatus.Refreshed, user, signIn, Token: NewToken(2), ExpiresAt: _clock.GetUtcNow().AddHours(1), EndsAt: _clock.GetUtcNow().AddHours(12), Generation: 2), null, KeyUnavailable: true),
            new(new RefreshResult(RefreshStatus.Refreshed, user, signIn, Token: NewToken(2), ExpiresAt: _clock.GetUtcNow().AddHours(1), EndsAt: _clock.GetUtcNow().AddHours(12), Generation: 2), "access"),
        ];

        foreach (var outcome in outcomes)
        {
            var renewals = Renewals(_ => Task.FromResult(Answer(RenewalResponse.Of(outcome))));
            Assert.Equal(outcome, await renewals.RenewAsync(NewToken(1), null, Browser, Token));
        }
    }

    [Fact]
    public async Task A_text_that_is_no_refresh_token_is_not_sent()
    {
        var renewals = Renewals(static _ => throw new InvalidOperationException("Nothing is asked."));

        Assert.Equal(RefreshStatus.Invalid, (await renewals.RenewAsync("nothing", null, Browser, Token)).Result.Status);
    }

    [Fact]
    public async Task A_proof_of_a_device_is_never_passed_on()
    {
        var renewals = Renewals(static _ => throw new HttpRequestException(HttpRequestError.ConnectionError));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => renewals.RenewAsync(NewToken(1), 1, Browser, Token));
        Assert.IsNotType<SignInUnavailableException>(exception);
    }

    [Fact]
    public async Task A_browser_that_went_away_says_nothing_about_the_server()
    {
        using var browser = new CancellationTokenSource();
        var gone = true;
        var renewals = Renewals(async _ =>
        {
            if (gone)
            {
                await browser.CancelAsync();
                throw new OperationCanceledException(browser.Token);
            }

            return Answer(Renewed(NewToken(2)));
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => renewals.RenewAsync(NewToken(1), null, Browser, browser.Token));
        gone = false;
        Assert.Equal(RefreshStatus.Refreshed, (await renewals.RenewAsync(NewToken(1), null, Browser, Token)).Result.Status);
    }

    [Fact]
    public async Task Neither_the_log_nor_an_exception_nor_a_message_shows_a_token()
    {
        var presented = NewToken(1);
        var rotated = NewToken(2);
        var renewals = Renewals(_ => Task.FromResult(Answer(Renewed(rotated) with { SignInId = null })));
        var broken = Renewals(_ => throw new HttpRequestException(HttpRequestError.ConnectionError));

        var exception = await Assert.ThrowsAsync<SignInUnavailableException>(() => renewals.RenewAsync(presented, null, Browser, Token));
        var unanswered = await Assert.ThrowsAsync<SignInUnavailableException>(() => broken.RenewAsync(presented, null, Browser, Token));

        string[] texts =
        [
            exception.ToString(),
            unanswered.ToString(),
            new RenewalRequest(presented, null, null).ToString(),
            Renewed(rotated).ToString(),
            new RenewalOutcome(new RefreshResult(RefreshStatus.Refreshed, Token: rotated), "access").ToString(),
            .. _log.Messages,
        ];
        Assert.NotEmpty(_log.Messages);
        Assert.All(texts, text =>
        {
            Assert.DoesNotContain(presented, text, StringComparison.Ordinal);
            Assert.DoesNotContain(rotated, text, StringComparison.Ordinal);
        });
    }

    /// <summary>
    /// Writes an answer of the server.
    /// </summary>
    /// <param name="answer">The answer.</param>
    /// <returns>The message.</returns>
    private static HttpResponseMessage Answer(RenewalResponse answer)
        => new(HttpStatusCode.OK) { Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(answer, BackChannelJson.Options)) };

    /// <summary>
    /// Makes a refresh token of the tests' sign-in.
    /// </summary>
    /// <param name="generation">Its generation.</param>
    /// <returns>The token.</returns>
    private string NewToken(int generation) => RefreshToken.Format(RefreshToken.NewKey(), _signIn, generation);

    /// <summary>
    /// Makes the answer of a renewed sign-in.
    /// </summary>
    /// <param name="token">The new refresh token.</param>
    /// <returns>The answer.</returns>
    private RenewalResponse Renewed(string token)
        => new(RenewalStatus.Renewed, Guid.CreateVersion7(), _signIn, true, "access", token, _clock.GetUtcNow(), "mfa", _clock.GetUtcNow().AddHours(1), _clock.GetUtcNow().AddHours(12), 2, false, null);

    /// <summary>
    /// Makes the renewals of a web process whose authentication server is a function.
    /// </summary>
    /// <param name="server">The server.</param>
    /// <returns>The renewals.</returns>
    private RemoteSignInRenewals Renewals(Func<HttpRequestMessage, Task<HttpResponseMessage>> server)
        => new(new AuthServerClient(
            new Clients(server),
            Options.Create(new AuthServerOptions { Url = "https://auth.test:8444" }),
            new LogThrottle(_clock),
            _clock,
            _log));

    /// <summary>
    /// Makes HTTP clients of the server.
    /// </summary>
    /// <param name="server">The server.</param>
    private sealed class Clients(Func<HttpRequestMessage, Task<HttpResponseMessage>> server) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new Server(server));
    }

    /// <summary>
    /// A server that is a function.
    /// </summary>
    /// <param name="answer">The function.</param>
    private sealed class Server(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }
}
