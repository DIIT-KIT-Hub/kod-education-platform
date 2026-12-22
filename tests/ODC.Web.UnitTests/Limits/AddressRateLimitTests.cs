using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.Web.Limits;

namespace ODC.Web.UnitTests.Limits;

/// <summary>
/// The first limit of a request (audit RATE-03): by the client's address, for every path, before the sign-in is read.
/// </summary>
public sealed class AddressRateLimitTests : IDisposable
{
    /// <summary>
    /// The limiter of the tests: four requests at once from one client.
    /// </summary>
    private readonly AddressRateLimiter _limiter = new(Options.Create(new RateLimitOptions { AddressBurst = 4, AddressPerSecond = 1 }));

    /// <inheritdoc />
    public void Dispose() => _limiter.Dispose();

    [Theory]
    [InlineData("/")]
    [InlineData("/documents")]
    [InlineData("/health/ready")]
    [InlineData("/api/v1/auth/context")]
    public async Task A_flood_of_any_path_is_refused_with_the_time_to_wait_and_goes_no_further(string path)
    {
        var reached = 0;
        var middleware = new AddressRateLimitMiddleware(
            _ =>
            {
                reached++;
                return Task.CompletedTask;
            },
            _limiter,
            new LogThrottle(new FakeTimeProvider()),
            NullLogger<AddressRateLimitMiddleware>.Instance);
        HttpContext last = Request(path, "203.0.113.7");
        for (var i = 0; i < 5; i++)
        {
            last = Request(path, "203.0.113.7");
            await middleware.InvokeAsync(last);
        }

        Assert.Equal(4, reached);
        Assert.Equal(StatusCodes.Status429TooManyRequests, last.Response.StatusCode);
        Assert.Equal("1", last.Response.Headers.RetryAfter.ToString());
        Assert.True(AddressRateLimitMiddleware.Refused(last));

        // Another client is not affected.
        await middleware.InvokeAsync(Request(path, "203.0.113.8"));
        Assert.Equal(5, reached);
    }

    [Fact]
    public void A_fresh_ipv6_network_for_every_request_meets_the_limit_of_the_wider_one()
    {
        var passed = 0;
        for (var i = 0; i < 40; i++)
        {
            using var refusal = _limiter.Refuse(Request("/", $"2001:db8:1:{i:x}::1"));
            passed += refusal is null ? 1 : 0;
        }

        // Three times the limit of a client for the /56 (a token more when a second passes meanwhile).
        Assert.InRange(passed, 12, 18);
    }

    /// <summary>
    /// A request from an address.
    /// </summary>
    /// <param name="path">The path.</param>
    /// <param name="address">The address.</param>
    /// <returns>The request.</returns>
    private static DefaultHttpContext Request(string path, string address)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().AddProblemDetails().BuildServiceProvider() };
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return context;
    }
}
