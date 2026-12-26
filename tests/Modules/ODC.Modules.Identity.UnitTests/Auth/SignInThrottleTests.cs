using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Options;
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Security;

namespace ODC.Modules.Identity.UnitTests.Auth;

/// <summary>
/// The sign-in throttle of a source (typed address and client): a guessing source waits, the owner elsewhere does not,
/// parallel attempts are reserved one by one (review R1-T01), every spelling of an address counts together (R1-T03) and
/// the map keeps its bound (R1-N03).
/// </summary>
public sealed class SignInThrottleTests
{
    /// <summary>
    /// The clock of the test.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The default limits.
    /// </summary>
    private readonly SignInThrottleOptions _limits = new();

    [Fact]
    public void A_source_waits_after_the_free_failures_and_longer_after_each_further_one()
    {
        var throttle = Create();
        var user = Key("user@example.com");
        for (var i = 0; i < _limits.FreeFailures - 1; i++)
        {
            Assert.True(throttle.TryReserve(user, "10.0.0.1", out _));
        }

        // The attempt that reaches the free failures goes on; the wait starts with it.
        Assert.True(throttle.TryReserve(Key(" User@Example.com "), "10.0.0.1", out _));
        Assert.False(throttle.TryReserve(user, "10.0.0.1", out var first));
        Assert.Equal(TimeSpan.FromSeconds(30), first);

        _clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True(throttle.TryReserve(user, "10.0.0.1", out _));
        Assert.False(throttle.TryReserve(user, "10.0.0.1", out var second));
        Assert.Equal(TimeSpan.FromSeconds(60), second);

        // Another client and another account are not affected; the right password forgets the source.
        Assert.True(throttle.TryReserve(user, "10.0.0.2", out _));
        Assert.True(throttle.TryReserve(Key("other@example.com"), "10.0.0.1", out _));
        throttle.Release(user, "10.0.0.1");
        Assert.True(throttle.TryReserve(user, "10.0.0.1", out _));
    }

    [Fact]
    public void An_ipv6_client_counts_by_its_64_prefix()
    {
        var throttle = Create();
        var user = Key("user@example.com");
        for (var i = 0; i < _limits.FreeFailures; i++)
        {
            Assert.True(throttle.TryReserve(user, $"2001:db8:1:2::{i + 1:x}", out _));
        }

        Assert.False(throttle.TryReserve(user, "2001:db8:1:2:ffff::9", out _));
        Assert.True(throttle.TryReserve(user, "2001:db8:1:3::1", out _));
        Assert.Equal(ClientAddress.Key("10.0.0.1"), ClientAddress.Key("::ffff:10.0.0.1"));
    }

    [Fact]
    public void A_subscriber_who_changes_ipv6_networks_waits_as_well()
    {
        // Audit RATE-09: a fresh /64 for every attempt never waited; a subscriber has 256 or 65 536 of them.
        var throttle = Create();
        var user = Key("user@example.com");
        var passed = Enumerable.Range(0, 100).Count(i => throttle.TryReserve(user, $"2001:db8:1:{i:x}::1", out _));
        Assert.Equal(_limits.FreeFailures * 3, passed);

        // Across the /48 ten times as many; another subscriber and another account go on.
        passed += Enumerable.Range(1, 200).Count(i => throttle.TryReserve(user, $"2001:db8:1:{i * 256:x}::1", out _));
        Assert.Equal(_limits.FreeFailures * 10, passed);
        Assert.True(throttle.TryReserve(user, "2001:db8:2::1", out _));
        Assert.True(throttle.TryReserve(Key("other@example.com"), "2001:db8:1:1::1", out _));
    }

    [Fact]
    public void The_right_password_takes_only_its_own_failures_from_the_wider_networks()
    {
        var throttle = Create();
        var user = Key("user@example.com");
        for (var i = 0; i < (_limits.FreeFailures * 3) - 2; i++)
        {
            Assert.True(throttle.TryReserve(user, $"2001:db8:1:{i:x}::1", out _));
        }

        // The owner, from a network of their own in the same /56, fails once and then is right.
        Assert.True(throttle.TryReserve(user, "2001:db8:1:ff::1", out _));
        Assert.True(throttle.TryReserve(user, "2001:db8:1:ff::1", out _));
        throttle.Release(user, "2001:db8:1:ff::1");

        // The guesses of the others stay counted: two more, and the /56 waits.
        Assert.True(throttle.TryReserve(user, "2001:db8:1:a0::1", out _));
        Assert.True(throttle.TryReserve(user, "2001:db8:1:a1::1", out _));
        Assert.False(throttle.TryReserve(user, "2001:db8:1:a2::1", out _));
    }

    [Fact]
    public void Parallel_attempts_of_one_source_never_pass_more_than_the_free_failures()
    {
        // R1-T01: the wait was checked before hashing and the failure counted after it, so parallel requests passed
        // together. Reserving under the lock that checks the wait lets exactly the free failures through.
        var throttle = Create();
        var user = Key("racer@example.com");
        var passed = 0;
        using var start = new Barrier(32);
        var threads = Enumerable.Range(0, 32).Select(_ => new Thread(() =>
        {
            Assert.True(start.SignalAndWait(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "Not every request came to the start: one failed before it.");
            for (var i = 0; i < 10; i++)
            {
                if (throttle.TryReserve(user, "10.0.0.7", out TimeSpan _))
                {
                    Interlocked.Increment(ref passed);
                }
            }
        })).ToList();
        threads.ForEach(static t => t.Start());
        threads.ForEach(static t => t.Join());

        Assert.Equal(_limits.FreeFailures, passed);
    }

    [Fact]
    public void Every_spelling_of_an_address_that_finds_the_same_account_counts_together()
    {
        // R1-T03: the Kelvin sign (U+212A) and a decomposed accent find the same account in Identity, so they share the
        // counter; keyed with ToUpperInvariant alone, each spelling had a counter of its own.
        var throttle = Create();
        for (var i = 0; i < _limits.FreeFailures; i++)
        {
            var spelling = (i % 3) switch
            {
                0 => "kate.josé@example.com",
                1 => "Kate.josé@example.com",
                _ => "KATE.JOSÉ@EXAMPLE.COM",
            };
            Assert.True(throttle.TryReserve(Key(spelling), "10.0.0.9", out _));
        }

        Assert.False(throttle.TryReserve(Key("kate.josé@example.com"), "10.0.0.9", out _));
        Assert.Equal(SignInGuardStore.AddressKey(Normalize("Kate@example.com")), SignInGuardStore.AddressKey(Normalize("kate@example.com")));
    }

    [Fact]
    public void A_long_guess_waits_at_most_the_longest_delay_without_overflow()
    {
        var throttle = Create(static options => options.MaxDelay = TimeSpan.FromDays(1));
        var user = Key("patient@example.com");
        TimeSpan wait = default;
        for (var i = 0; i < 200; i++)
        {
            while (!throttle.TryReserve(user, "10.0.0.3", out wait))
            {
                _clock.Advance(wait);
            }
        }

        Assert.False(throttle.TryReserve(user, "10.0.0.3", out wait));
        Assert.Equal(TimeSpan.FromDays(1), wait);
    }

    [Fact]
    public void The_map_never_holds_more_counters_than_its_bound_and_keeps_the_longest_waits()
    {
        // R1-N03: the bound was only looked at once a minute; now every new counter makes room first.
        var throttle = Create(static options => options.MaxSources = 1000);

        // A guesser who waits long: its counter must survive the flood.
        var guessed = Key("target@example.com");
        for (var i = 0; i < _limits.FreeFailures; i++)
        {
            Assert.True(throttle.TryReserve(guessed, "10.9.9.9", out _));
        }

        for (var i = 0; i < 5000; i++)
        {
            Assert.True(throttle.TryReserve(Key($"flood{i}@example.com"), $"10.1.{i / 256}.{i % 256}", out _));
            Assert.True(throttle.Count <= 1000);
        }

        Assert.False(throttle.TryReserve(guessed, "10.9.9.9", out _));
    }

    [Fact]
    public void A_clean_up_always_leaves_a_tenth_of_the_bound_free()
    {
        // R1-Q05: a full map whose forgotten counters freed a single place cleaned up (a pass over the whole map) at
        // every insertion; now each clean-up leaves a tenth of the bound for the insertions after it.
        var throttle = Create(static options => options.MaxSources = 100);
        Assert.True(throttle.TryReserve(Key("forgotten@example.com"), "10.2.0.1", out _));
        _clock.Advance(_limits.SourceWindow + TimeSpan.FromSeconds(1));
        for (var i = 0; i < 99; i++)
        {
            Assert.True(throttle.TryReserve(Key($"fresh{i}@example.com"), $"10.3.0.{i + 1}", out _));
        }

        Assert.Equal(100, throttle.Count);
        Assert.True(throttle.TryReserve(Key("next@example.com"), "10.4.0.1", out _));
        Assert.Equal(91, throttle.Count);
    }

    [Theory]
    [InlineData(1, 5, 15, 50)]
    [InlineData(2, 3, 8, 25)]
    [InlineData(3, 2, 5, 17)]
    [InlineData(64, 2, 2, 2)]
    public void A_server_allows_its_share_of_the_free_failures_of_every_network(int servers, int own, int wide, int widest)
    {
        // Every server allowed the whole number, so a source guessing on all of them had as many times more.
        var throttle = Create(servers: servers);
        var user = Key("user@example.com");

        Assert.Equal(own, Enumerable.Range(0, 100).Count(_ => throttle.TryReserve(user, "10.0.0.1", out TimeSpan _)));

        // A new /64 for every attempt: the /56 allows its share, and across the /48 its own.
        var passed = Enumerable.Range(0, 100).Count(i => throttle.TryReserve(user, $"2001:db8:1:{i:x}::1", out TimeSpan _));
        Assert.Equal(wide, passed);
        passed += Enumerable.Range(1, 200).Count(i => throttle.TryReserve(user, $"2001:db8:1:{i * 256:x}::1", out TimeSpan _));
        Assert.Equal(widest, passed);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(64)]
    public void One_mistyped_password_never_waits_however_many_servers_there_are(int servers)
    {
        var throttle = Create(servers: servers);
        var user = Key("owner@example.com");

        Assert.True(throttle.TryReserve(user, "10.0.0.1", out _));
        Assert.True(throttle.TryReserve(user, "10.0.0.1", out _));
        throttle.Release(user, "10.0.0.1");
        Assert.Equal(0, throttle.Count);

        // A setting stricter than that stands as it is.
        var strict = Create(static options => options.FreeFailures = 1, servers);
        Assert.True(strict.TryReserve(user, "10.0.0.1", out _));
        Assert.False(strict.TryReserve(user, "10.0.0.1", out _));
    }

    [Fact]
    public void Settings_under_which_a_source_never_waits_are_refused()
    {
        var settings = new SignInSettings();
        Assert.True(settings.Validate(null, _limits).Succeeded);
        Assert.True(settings.Validate(null, new SignInThrottleOptions { FreeFailures = _limits.AccountLockThreshold }).Succeeded);

        var refused = settings.Validate(null, new SignInThrottleOptions { FreeFailures = _limits.AccountLockThreshold + 1 });
        Assert.Contains("FreeFailures", Assert.Single(refused.Failures!), StringComparison.Ordinal);
    }

    /// <summary>
    /// Normalizes an address like the cabinet's Identity does.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The normalized address.</returns>
    private static string Normalize(string email) => new EmailLookupNormalizer().NormalizeEmail(email.Trim())!;

    /// <summary>
    /// The key of a typed address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The key.</returns>
    private static string Key(string email) => SignInGuardStore.AddressKey(Normalize(email));

    /// <summary>
    /// Creates a throttle with the default limits, changed by the test.
    /// </summary>
    /// <param name="change">The change of the limits.</param>
    /// <param name="servers">The servers of the cabinet.</param>
    /// <returns>The throttle.</returns>
    private SignInThrottle Create(Action<SignInThrottleOptions>? change = null, int servers = 1)
    {
        var options = new SignInThrottleOptions();
        change?.Invoke(options);
        return new SignInThrottle(Options.Create(options), Options.Create(new OrganizationOptions { Servers = servers }), _clock);
    }
}
