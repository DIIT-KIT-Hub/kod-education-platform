using Microsoft.AspNetCore.Http;
using ODC.Platform.Endpoints;
using ODC.Platform.Security;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Security;

/// <summary>
/// The networks a client is counted under (audit RATE-09) and the time a refusal asks to wait (audit RATE-11).
/// </summary>
public sealed class ClientAddressTests
{
    [Fact]
    public void An_ipv6_client_is_counted_by_its_64_its_56_and_its_48()
    {
        Assert.Equal([("2001:db8:1:2ff::/64", 1), ("2001:db8:1:200::/56", 3), ("2001:db8:1::/48", 10)], ClientAddress.Keys("2001:db8:1:2ff:a:b:c:d"));
        Assert.Equal([("203.0.113.7", 1)], ClientAddress.Keys("203.0.113.7"));
        Assert.Equal([("203.0.113.7", 1)], ClientAddress.Keys("::ffff:203.0.113.7"));
        Assert.Equal([("unknown", 1)], ClientAddress.Keys(null));
    }

    [Fact]
    public void A_subscriber_is_an_ipv4_address_or_an_ipv6_48()
    {
        Assert.Equal(ClientAddress.SubscriberKey("2001:db8:1:2::1"), ClientAddress.SubscriberKey("2001:db8:1:ffff::9"));
        Assert.NotEqual(ClientAddress.SubscriberKey("2001:db8:1::1"), ClientAddress.SubscriberKey("2001:db8:2::1"));
        Assert.Equal("203.0.113.7", ClientAddress.SubscriberKey("203.0.113.7"));
    }

    [Fact]
    public void The_time_of_an_error_becomes_the_header_and_leaves_the_body()
    {
        var problem = new Error("x", "y", ErrorType.TooManyRequests) { RetryAfter = TimeSpan.FromSeconds(41.2) }.ToProblem();
        var response = new DefaultHttpContext().Response;

        RetryAfter.Apply(response, problem.StatusCode, problem.ProblemDetails.Extensions);

        Assert.Equal("42", response.Headers.RetryAfter.ToString());
        Assert.Equal(["code"], problem.ProblemDetails.Extensions.Keys);
    }

    [Theory]
    [InlineData(StatusCodes.Status429TooManyRequests, "10")]
    [InlineData(StatusCodes.Status503ServiceUnavailable, "10")]
    [InlineData(StatusCodes.Status400BadRequest, "")]
    [InlineData(StatusCodes.Status500InternalServerError, "")]
    public void A_refusal_that_ends_by_itself_always_names_a_time(int status, string header)
    {
        var response = new DefaultHttpContext().Response;

        RetryAfter.Apply(response, status, new Dictionary<string, object?>(StringComparer.Ordinal));

        Assert.Equal(header, response.Headers.RetryAfter.ToString());
    }
}
