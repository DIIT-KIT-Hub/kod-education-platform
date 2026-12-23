using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Security;
using ODC.Web.Realtime;

namespace ODC.Web.UnitTests.Realtime;

/// <summary>
/// The limits of the live connection (audit RATE-07): the connections and the typing signals of one person.
/// </summary>
public sealed class LiveLimitsTests
{
    [Fact]
    public void A_person_has_a_limited_number_of_connections_and_gets_a_closed_ones_place_back()
    {
        var connections = Connections(2);
        var me = Guid.NewGuid();
        Assert.True(Open(connections, me, "a"));
        Assert.True(Open(connections, me, "b"));
        Assert.True(connections.IsFull(me));

        Assert.False(Open(connections, me, "c"));
        Assert.True(Open(connections, Guid.NewGuid(), "d"));

        // The refused connection closes too: it held no place, so it gives none back.
        connections.Remove(me, "c");
        Assert.False(Open(connections, me, "e"));
        connections.Remove(me, "a");
        Assert.True(Open(connections, me, "e"));
    }

    [Theory]
    [InlineData("/api/v1/live/negotiate", 429)]
    [InlineData("/API/v1/live/negotiate", 429)]
    [InlineData("/api/v1/documents", 200)]
    public async Task The_negotiation_over_the_limit_is_refused_with_the_time_to_wait(string path, int status)
    {
        var connections = Connections(1);
        var me = Guid.NewGuid();
        Open(connections, me, "a");
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider(),
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Subject, me.ToString())], "test")),
        };
        context.Request.Path = path;

        await new LiveConnectionLimitMiddleware(static _ => Task.CompletedTask, connections).InvokeAsync(context);

        Assert.Equal(status, context.Response.StatusCode);
        Assert.Equal(status == 429 ? "30" : string.Empty, context.Response.Headers.RetryAfter.ToString());
    }

    [Fact]
    public void Typing_passes_once_in_two_seconds_for_a_chat_and_for_a_few_chats_at_once()
    {
        var clock = new FakeTimeProvider();
        var typing = new TypingSignals(clock);
        var me = Guid.NewGuid();
        var chat = Guid.NewGuid();
        Assert.True(typing.TryPass(me, chat));
        Assert.False(typing.TryPass(me, chat));
        Assert.True(typing.TryPass(Guid.NewGuid(), chat));

        var others = Enumerable.Range(0, 10).Count(_ => typing.TryPass(me, Guid.NewGuid()));
        Assert.Equal(TypingSignals.MaxChats - 1, others);

        clock.Advance(TimeSpan.FromSeconds(2));
        Assert.True(typing.TryPass(me, chat));
    }

    /// <summary>
    /// The connections with a limit.
    /// </summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The connections.</returns>
    private static LiveConnections Connections(int limit) => new(Options.Create(new RateLimitOptions { LiveConnections = limit }));

    /// <summary>
    /// Opens a connection of a sign-in of its own.
    /// </summary>
    /// <param name="connections">The connections.</param>
    /// <param name="person">The person.</param>
    /// <param name="connectionId">The connection.</param>
    /// <returns>Whether it was admitted.</returns>
    private static bool Open(LiveConnections connections, Guid person, string connectionId)
        => connections.TryAdd(person, Guid.NewGuid(), connectionId, static () => { });
}
