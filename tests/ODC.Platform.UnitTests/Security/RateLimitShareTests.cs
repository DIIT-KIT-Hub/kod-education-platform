using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Modules;
using ODC.Platform.Security;

namespace ODC.Platform.UnitTests.Security;

/// <summary>
/// One server's share of the cabinet's rate limits (review RATE-N1): with one server the whole, with several a part of
/// the limits over time, while the requests under way at once stay each server's own.
/// </summary>
public sealed class RateLimitShareTests
{
    [Theory]
    [InlineData(300, 1, 300)]
    [InlineData(300, 3, 100)]
    [InlineData(100, 3, 34)]
    [InlineData(5, 64, 1)]
    [InlineData(int.MaxValue, 2, 1_073_741_824)]
    [InlineData(0, 3, 0)]
    public void A_server_enforces_the_limit_divided_among_the_servers_and_rounded_up(int limit, int servers, int expected)
        => Assert.Equal(expected, RateLimitShare.Of(limit, servers));

    [Fact]
    public void A_cabinet_without_a_server_is_a_mistake()
        => Assert.Throws<ArgumentOutOfRangeException>(static () => RateLimitShare.Of(10, 0));

    [Fact]
    public void The_general_limits_over_time_are_shared_and_those_at_once_are_not()
    {
        var whole = new RateLimitOptions();
        var alone = new RateLimitOptions();
        var shared = new RateLimitOptions();
        alone.ShareAmong(1);
        shared.ShareAmong(4);

        // Under way at once: each server's own. The refused addresses: counted by the master database for every server.
        string[] own = [nameof(RateLimitOptions.ApiAtOnce), nameof(RateLimitOptions.LiveConnections), nameof(RateLimitOptions.ForeignAddresses)];
        Assert.All(typeof(RateLimitOptions).GetProperties(), property =>
        {
            var limit = (int)property.GetValue(whole)!;
            Assert.Equal(limit, property.GetValue(alone));
            Assert.Equal(own.Contains(property.Name) ? limit : RateLimitShare.Of(limit, 4), property.GetValue(shared));
        });
    }

    [Fact]
    public async Task A_limit_of_a_module_lets_a_person_through_only_for_the_share_of_the_server()
    {
        await using var services = new ServiceCollection().AddSingleton(Options.Create(new OrganizationOptions { Servers = 3 })).BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };

        using var window = PersonRateLimits.Within(context, "window", 10, TimeSpan.FromHours(1)).Factory("window");
        using var chain = PersonRateLimits.Within(context, "chain", (30, TimeSpan.FromHours(1)), (6, TimeSpan.FromDays(1))).Factory("chain");
        using var atOnce = PersonRateLimits.AtOnce(context, "at-once", 5).Factory("at-once");

        Assert.Equal(4, Passed(window));
        Assert.Equal(2, Passed(chain));
        Assert.Equal(5, Passed(atOnce));
    }

    [Theory]
    [InlineData(ProcessRole.Web, 4)]
    [InlineData(ProcessRole.Auth, 6)]
    public async Task A_process_shares_a_limit_with_those_that_answer_the_same_addresses(ProcessRole role, int expected)
    {
        await using var services = new ServiceCollection()
            .AddProcessRole(role)
            .AddSingleton(Options.Create(new OrganizationOptions { Servers = 3, AuthServers = 2 }))
            .BuildServiceProvider();

        Assert.Equal(expected, RateLimitShare.Of(new DefaultHttpContext { RequestServices = services }, 12));
    }

    [Fact]
    public void Without_authentication_servers_every_server_signs_people_in()
    {
        Assert.Equal(3, new OrganizationOptions { Servers = 3 }.Issuers());
        Assert.Equal(1, new OrganizationOptions { Servers = 3, AuthServers = 1 }.Issuers());
    }

    /// <summary>
    /// Counts how many of twenty requests pass, all of them under way at once.
    /// </summary>
    /// <param name="limiter">The limiter.</param>
    /// <returns>Those that passed.</returns>
    private static int Passed(System.Threading.RateLimiting.RateLimiter limiter)
    {
        var leases = Enumerable.Range(0, 20).Select(_ => limiter.AttemptAcquire()).ToList();
        var passed = leases.Count(static lease => lease.IsAcquired);
        leases.ForEach(static lease => lease.Dispose());
        return passed;
    }
}
