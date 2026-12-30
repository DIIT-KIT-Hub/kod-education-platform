using System.Data.Common;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.DeviceBinding;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.UnitTests.Infrastructure.Identity;

/// <summary>
/// Refresh token rotation with replay detection (RFC 9700 §4.14.2) on PostgreSQL (the store's concurrency check and the
/// foreign key to the account are the real ones), including two requests of one browser at the same moment.
/// </summary>
public sealed class RefreshTokenRotationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The security stamp of the test user.
    /// </summary>
    private const string Stamp = "STAMP-1";

    /// <summary>
    /// The services (database context per scope).
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// The controllable clock.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 10, 30, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// Runs something right before a family is deleted.
    /// </summary>
    private readonly DeletionHook _deletion = new();

    /// <summary>
    /// The keys the servers share.
    /// </summary>
    private readonly EphemeralDataProtectionProvider _keys = new();

    /// <summary>
    /// The store under test.
    /// </summary>
    private readonly RefreshTokenStore _store;

    /// <summary>
    /// The store of another server: the same database and keys, a memory of its own.
    /// </summary>
    private readonly RefreshTokenStore _otherServer;

    /// <summary>
    /// The test user.
    /// </summary>
    private readonly Guid _userId;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTokenRotationTests"/> class on an emptied test database
    /// with one account.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public RefreshTokenRotationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _services = new ServiceCollection()
            .AddScoped(_ => new MasterDbContext(new DbContextOptionsBuilder<MasterDbContext>(database.MasterOptions).AddInterceptors(_deletion).Options))
            .BuildServiceProvider();
        using (var master = new MasterDbContext(database.MasterOptions))
        {
            var user = new User($"{Guid.NewGuid():N}@example.com", "Тестенко", "Тест", null) { SecurityStamp = Stamp, PasswordHash = "hash" };
            master.Users.Add(user);
            master.SaveChanges();
            _userId = user.Id;
        }

        _store = Server();
        _otherServer = Server();
    }

    /// <inheritdoc />
    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task Every_refresh_rotates_the_token()
    {
        var first = await SignInAsync();

        var second = await RefreshAsync(first.Token!);
        Assert.Equal(RefreshStatus.Refreshed, second.Status);
        Assert.NotEqual(first.Token, second.Token);
        Assert.Equal(first.SignIn!.Id, second.SignIn!.Id);

        _clock.Advance(TimeSpan.FromMinutes(5));
        var third = await RefreshAsync(second.Token!);
        Assert.Equal(RefreshStatus.Refreshed, third.Status);
        Assert.NotEqual(second.Token, third.Token);
        Assert.Equal(1, await FamiliesAsync());
    }

    [Fact]
    public async Task A_parallel_request_with_the_previous_token_gets_the_current_one_within_the_reuse_interval()
    {
        var first = await SignInAsync();
        var rotated = await RefreshAsync(first.Token!);

        _clock.Advance(TimeSpan.FromSeconds(10));
        var raced = await RefreshAsync(first.Token!);

        Assert.Equal(RefreshStatus.Refreshed, raced.Status);
        Assert.Equal(rotated.Token, raced.Token);
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(rotated.Token!)).Status);
    }

    [Fact]
    public async Task Two_requests_with_the_same_token_at_the_same_moment_both_go_on_with_one_rotation()
    {
        var first = await SignInAsync();

        var both = await Task.WhenAll(RefreshAsync(first.Token!), RefreshAsync(first.Token!));

        Assert.All(both, static r => Assert.Equal(RefreshStatus.Refreshed, r.Status));
        Assert.Equal(both[0].Token, both[1].Token);
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(both[0].Token!)).Status);
        Assert.Equal(1, await FamiliesAsync());
    }

    [Fact]
    public async Task A_rotated_token_coming_back_later_revokes_the_whole_family()
    {
        var first = await SignInAsync();
        var rotated = await RefreshAsync(first.Token!);

        // An attacker replays the stolen first token after the reuse interval.
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(RefreshStatus.Reused, (await RefreshAsync(first.Token!)).Status);

        // The legitimate holder of the newest token is signed out too: the family is gone.
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(rotated.Token!)).Status);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Fact]
    public async Task Any_older_generation_counts_as_reuse()
    {
        var first = await SignInAsync();
        var second = await RefreshAsync(first.Token!);
        _clock.Advance(TimeSpan.FromSeconds(5));
        var third = await RefreshAsync(second.Token!);
        Assert.Equal(RefreshStatus.Refreshed, third.Status);

        // Generation 0 is two rotations old: no grace, even inside the reuse interval of generation 1.
        Assert.Equal(RefreshStatus.Reused, (await RefreshAsync(first.Token!)).Status);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Fact]
    public async Task Forged_tokens_are_rejected_without_touching_the_family()
    {
        var first = await SignInAsync();
        var bytes = System.Buffers.Text.Base64Url.DecodeFromChars(first.Token);
        bytes[^1] ^= 0x01;
        var forged = System.Buffers.Text.Base64Url.EncodeToString(bytes);

        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(forged)).Status);
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync("not-a-token")).Status);
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(first.Token!)).Status);
    }

    [Fact]
    public async Task A_sign_in_that_renews_too_often_is_put_off_and_goes_on_afterwards()
    {
        // Review PIPE-03: the holder of a refresh token rotated it as often as the network allowed.
        var token = (await SignInAsync()).Token!;
        var other = await SignInAsync();
        for (var i = 0; i < RenewalLimiter.MaxRotations; i++)
        {
            var refreshed = await RefreshAsync(token);
            Assert.Equal(RefreshStatus.Refreshed, refreshed.Status);
            token = refreshed.Token!;
        }

        _clock.Advance(TimeSpan.FromSeconds(20));
        var refused = await RefreshAsync(token);
        Assert.Equal((RefreshStatus.Limited, null, RenewalLimiter.Period - TimeSpan.FromSeconds(20)), (refused.Status, refused.Token, refused.RetryAfter));

        // Nobody else's share is used up, and nothing was rotated: the same token goes on once the minute is over.
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(other.Token!)).Status);
        _clock.Advance(refused.RetryAfter);
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(token)).Status);
    }

    [Fact]
    public async Task Forged_tokens_and_parallel_requests_use_up_no_rotations()
    {
        var first = await SignInAsync();
        var bytes = System.Buffers.Text.Base64Url.DecodeFromChars(first.Token);
        bytes[^1] ^= 0x01;
        var forged = System.Buffers.Text.Base64Url.EncodeToString(bytes);
        for (var i = 0; i <= RenewalLimiter.MaxRotations; i++)
        {
            Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(forged)).Status);
        }

        var second = await RefreshAsync(first.Token!);
        for (var i = 0; i < RenewalLimiter.MaxRepeats; i++)
        {
            Assert.Equal((RefreshStatus.Refreshed, second.Token), await RepeatAsync());
        }

        // The answers to the previous token have a share of their own, and its end leaves the rotations alone.
        Assert.Equal((RefreshStatus.Limited, null), await RepeatAsync());
        Assert.Equal(RefreshStatus.Refreshed, (await RefreshAsync(second.Token!)).Status);

        async Task<(RefreshStatus Status, string? Token)> RepeatAsync()
        {
            var repeated = await RefreshAsync(first.Token!);
            return (repeated.Status, repeated.Token);
        }
    }

    [Fact]
    public async Task A_reuse_revokes_a_sign_in_that_is_put_off_too()
    {
        var first = await SignInAsync();
        var token = first.Token!;
        for (var i = 0; i < RenewalLimiter.MaxRotations; i++)
        {
            token = (await RefreshAsync(token)).Token!;
        }

        Assert.Equal(RefreshStatus.Limited, (await RefreshAsync(token)).Status);
        Assert.Equal(RefreshStatus.Reused, (await RefreshAsync(first.Token!)).Status);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Fact]
    public async Task Several_servers_share_the_renewals_of_a_sign_in_and_a_reuse_still_revokes_it()
    {
        // Each server counted to the whole limit, so three of them let a sign-in renew three times as often.
        var servers = Enumerable.Range(0, 3).Select(_ => Server(servers: 3)).ToList();
        var first = await SignInAsync();
        var token = first.Token!;
        var rotated = 0;
        foreach (var server in servers)
        {
            for (var i = 0; i <= RenewalLimiter.MaxRotations; i++)
            {
                var refreshed = await server.RefreshAsync(token, provenGeneration: null, "127.0.0.1", "tests", CancellationToken.None);
                if (refreshed.Status == RefreshStatus.Limited)
                {
                    break;
                }

                Assert.Equal(RefreshStatus.Refreshed, refreshed.Status);
                token = refreshed.Token!;
                rotated++;
            }
        }

        Assert.Equal(RenewalLimiter.MaxRotations, rotated);
        Assert.Equal(RefreshStatus.Reused, (await servers[0].RefreshAsync(first.Token!, provenGeneration: null, "127.0.0.1", "tests", CancellationToken.None)).Status);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Fact]
    public async Task Refreshes_alone_do_not_keep_a_family_past_the_idle_timeout()
    {
        // JWT-03: an open page renews its tokens every few minutes with nobody in front of it, so the idle timeout never came.
        var signedIn = await SignInAsync();
        var end = _clock.GetUtcNow().AddHours(1);
        var token = signedIn.Token!;
        for (var i = 0; i < 11; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(5));
            var refreshed = await RefreshAsync(token);
            Assert.Equal((RefreshStatus.Refreshed, end), (refreshed.Status, refreshed.ExpiresAt));
            token = refreshed.Token!;
        }

        _clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(token)).Status);
    }

    [Fact]
    public async Task Activity_keeps_a_family_until_the_absolute_lifetime_and_no_longer()
    {
        var signedIn = await SignInAsync();
        var id = signedIn.SignIn!.Id;
        var signedInAt = _clock.GetUtcNow();
        Assert.Equal(signedInAt.AddHours(12), signedIn.EndsAt);
        Assert.Equal(new SignInLifetime(TimeSpan.FromHours(1), true), await _store.GetLifetimeAsync(id, _userId, CancellationToken.None));

        for (var i = 0; i < 15; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(45));
            var left = await _store.RecordActivityAsync(id, _userId, TimeSpan.Zero, CancellationToken.None);
            var absolute = signedInAt.AddHours(12) - _clock.GetUtcNow();
            Assert.Equal(absolute > TimeSpan.FromHours(1) ? new SignInLifetime(TimeSpan.FromHours(1), true) : new SignInLifetime(absolute, false), left);
        }

        _clock.Advance(TimeSpan.FromMinutes(45));
        Assert.Null(await _store.RecordActivityAsync(id, _userId, TimeSpan.Zero, CancellationToken.None));
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(signedIn.Token!)).Status);
    }

    [Fact]
    public async Task Activity_counts_from_when_it_was_and_brings_no_ended_sign_in_back()
    {
        var id = (await SignInAsync()).SignIn!.Id;
        _clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(TimeSpan.FromMinutes(50), (await _store.RecordActivityAsync(id, _userId, TimeSpan.FromMinutes(10), CancellationToken.None))?.Left);

        // An older report (another tab's) moves nothing back, nor does one of somebody else.
        Assert.Equal(TimeSpan.FromMinutes(50), (await _store.RecordActivityAsync(id, _userId, TimeSpan.FromMinutes(20), CancellationToken.None))?.Left);
        Assert.Null(await _store.RecordActivityAsync(id, Guid.CreateVersion7(), TimeSpan.Zero, CancellationToken.None));
        Assert.Equal(TimeSpan.FromMinutes(50), (await _store.GetLifetimeAsync(id, _userId, CancellationToken.None))?.Left);

        _clock.Advance(TimeSpan.FromMinutes(50));
        Assert.Null(await _store.RecordActivityAsync(id, _userId, TimeSpan.Zero, CancellationToken.None));
        Assert.Null(await _store.GetLifetimeAsync(id, _userId, CancellationToken.None));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_family_rotated_while_it_is_being_ended_ends_all_the_same(bool signOut)
    {
        // JWT-02: the deletion asked for the generation it had read; a parallel request rotated the token in between, the
        // deletion found no row, and the browser (or the thief) went on with the new token.
        var first = await SignInAsync();
        var second = await RefreshAsync(first.Token!);
        _clock.Advance(TimeSpan.FromMinutes(1));
        RefreshResult? raced = null;
        _deletion.Before(async () => raced = await RefreshAsync(second.Token!));

        if (signOut)
        {
            await _store.RevokeAsync(first.SignIn!.Id);
        }
        else
        {
            Assert.Equal(RefreshStatus.Reused, (await RefreshAsync(first.Token!)).Status);
        }

        Assert.Equal(RefreshStatus.Refreshed, raced?.Status);
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(raced!.Token!)).Status);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Theory]
    [InlineData("127.0.0.1", "tests", false)]
    [InlineData("::1", "tests", false)]
    [InlineData("127.0.0.1", "another browser", true)]
    [InlineData("203.0.113.7", "tests", true)]
    public async Task A_rotated_token_from_elsewhere_is_served_within_the_interval_and_reported_once(string address, string userAgent, bool reported)
    {
        var first = await SignInAsync();
        var second = await RefreshAsync(first.Token!);

        var copied = await _store.RefreshAsync(first.Token!, provenGeneration: null, address, userAgent, CancellationToken.None);
        var again = await _store.RefreshAsync(first.Token!, provenGeneration: null, address, userAgent, CancellationToken.None);

        Assert.Equal((RefreshStatus.Refreshed, second.Token, reported), (copied.Status, copied.Token, copied.FromElsewhere));
        Assert.Equal((RefreshStatus.Refreshed, false), (again.Status, again.FromElsewhere));
    }

    [Fact]
    public async Task A_reused_token_is_an_alarm_unless_it_is_the_last_one_back_in_its_own_browser()
    {
        // The answer with the new token was lost: the same browser sends the one before it, a minute later.
        var lost = await SignInAsync();
        await RefreshAsync(lost.Token!);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var own = await RefreshAsync(lost.Token!);
        Assert.Equal((RefreshStatus.Reused, false), (own.Status, own.FromElsewhere));

        var stolen = await SignInAsync();
        await RefreshAsync(stolen.Token!);
        _clock.Advance(TimeSpan.FromMinutes(1));
        var foreign = await _store.RefreshAsync(stolen.Token!, provenGeneration: null, "203.0.113.7", "tests", CancellationToken.None);
        Assert.Equal((RefreshStatus.Reused, true), (foreign.Status, foreign.FromElsewhere));

        var old = await SignInAsync();
        await RefreshAsync((await RefreshAsync(old.Token!)).Token!);
        var older = await RefreshAsync(old.Token!);
        Assert.Equal((RefreshStatus.Reused, true), (older.Status, older.FromElsewhere));
    }

    [Fact]
    public async Task A_bound_sign_in_is_renewed_by_the_cookie_alone_only_until_its_key_renewed_it_once()
    {
        using var device = new SoftwareDevice();
        var first = await SignInAsync();
        await BindAsync(first.SignIn!.Id, device);
        Assert.Equal(device.PublicKey, (await _store.FindDeviceAsync(first.Token!, CancellationToken.None))?.Key?.SubjectPublicKeyInfo);

        // Bound, not confirmed: a request that knows of no proof renews as before.
        var second = await RefreshAsync(first.Token!);
        Assert.Equal((RefreshStatus.Refreshed, false), (second.Status, second.NeedsDeviceProof));

        // The address that takes proofs asks for one all the same, of the current generation.
        Assert.Equal((RefreshStatus.ProofRequired, second.Generation), Asked(await ProveAsync(second.Token!, RefreshTokenStore.NoProof)));
        Assert.Equal((RefreshStatus.ProofRequired, second.Generation), Asked(await ProveAsync(second.Token!, second.Generation - 1)));
        var third = await ProveAsync(second.Token!, second.Generation);
        Assert.Equal((RefreshStatus.Refreshed, true, second.Generation + 1), (third.Status, third.NeedsDeviceProof, third.Generation));

        // Confirmed: the cookie alone renews nothing and ends nothing, and a proof worked once.
        var refused = await RefreshAsync(third.Token!);
        Assert.Equal((RefreshStatus.ProofRequired, third.Generation), Asked(refused));
        Assert.Null(refused.Token);
        Assert.Equal(first.SignIn.Id, refused.SignIn?.Id);
        Assert.Equal(RefreshStatus.ProofRequired, (await ProveAsync(third.Token!, second.Generation)).Status);
        Assert.Equal(RefreshStatus.Refreshed, (await ProveAsync(third.Token!, third.Generation)).Status);

        static (RefreshStatus Status, int Generation) Asked(RefreshResult result) => (result.Status, result.Generation);
    }

    [Fact]
    public async Task A_rotated_token_of_a_bound_sign_in_needs_the_proof_within_the_interval_and_is_a_reuse_after_it()
    {
        using var device = new SoftwareDevice();
        var first = await SignInAsync();
        await BindAsync(first.SignIn!.Id, device);
        var second = await ProveAsync(first.Token!, first.Generation);

        Assert.Equal(RefreshStatus.ProofRequired, (await RefreshAsync(first.Token!)).Status);
        var lost = await ProveAsync(first.Token!, second.Generation);
        Assert.Equal((RefreshStatus.Refreshed, second.Token), (lost.Status, lost.Token));

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(RefreshStatus.Reused, (await ProveAsync(first.Token!, RefreshTokenStore.NoProof)).Status);
        Assert.Equal(RefreshStatus.Invalid, (await ProveAsync(second.Token!, second.Generation)).Status);
        Assert.Null(await _store.FindDeviceAsync(second.Token!, CancellationToken.None));
    }

    [Theory]
    [InlineData("127.0.0.1", "tests", false)]
    [InlineData("::1", "tests", false)]
    [InlineData("127.0.0.1", "another browser", true)]
    [InlineData("203.0.113.7", "tests", true)]
    public async Task Review13_R1_a_cookie_of_a_bound_sign_in_that_comes_alone_from_elsewhere_is_reported_once(string address, string userAgent, bool reported)
    {
        // R1-D06: a stolen cookie of a sign-in bound to its device was refused without a word to its owner.
        using var device = new SoftwareDevice();
        var first = await SignInAsync();
        await BindAsync(first.SignIn!.Id, device);
        var second = await ProveAsync(first.Token!, first.Generation);
        _clock.Advance(TimeSpan.FromMinutes(5));

        // The browser asks for its challenge at the address of the proofs, on a new network too: that is no alarm.
        var asked = await _store.RefreshAsync(second.Token!, RefreshTokenStore.NoProof, address, userAgent, CancellationToken.None);
        Assert.Equal((RefreshStatus.ProofRequired, false), (asked.Status, asked.FromElsewhere));

        var copied = await _store.RefreshAsync(second.Token!, provenGeneration: null, address, userAgent, CancellationToken.None);
        var again = await _store.RefreshAsync(second.Token!, provenGeneration: null, address, userAgent, CancellationToken.None);
        Assert.Equal((RefreshStatus.ProofRequired, reported), (copied.Status, copied.FromElsewhere));
        Assert.Equal((RefreshStatus.ProofRequired, false), (again.Status, again.FromElsewhere));

        // The browser with the key goes on.
        Assert.Equal(RefreshStatus.Refreshed, (await ProveAsync(second.Token!, second.Generation)).Status);
    }

    [Theory]
    [InlineData("127.0.0.1", "tests", false)]
    [InlineData("127.0.0.1", "another browser", true)]
    [InlineData("203.0.113.7", "tests", true)]
    public async Task A_wrong_proof_from_elsewhere_is_told_to_the_owner_once(string address, string userAgent, bool reported)
    {
        // Review R1-D03: wrong proofs with a copied cookie left an audit entry only.
        using var device = new SoftwareDevice();
        var first = await SignInAsync();
        await BindAsync(first.SignIn!.Id, device);
        await ProveAsync(first.Token!, first.Generation);

        Assert.Equal(reported, await _store.ClaimCopyReportAsync(first.SignIn.Id, address, userAgent));
        Assert.False(await _store.ClaimCopyReportAsync(first.SignIn.Id, address, userAgent));
        Assert.False(await _store.ClaimCopyReportAsync(Guid.CreateVersion7(), address, userAgent));
    }

    [Fact]
    public async Task Only_an_authentic_token_finds_the_device_of_its_sign_in()
    {
        var unbound = await SignInAsync();
        var found = await _store.FindDeviceAsync(unbound.Token!, CancellationToken.None);
        Assert.Equal((unbound.SignIn!.Id, _userId), (found?.FamilyId, found?.UserId));
        Assert.Null(found!.Key);

        var forged = RefreshToken.Format(new byte[32], unbound.SignIn.Id, unbound.Generation);
        Assert.Null(await _store.FindDeviceAsync(forged, CancellationToken.None));
        Assert.Null(await _store.FindDeviceAsync("not-a-token", CancellationToken.None));
    }

    [Fact]
    public void Only_a_bound_sign_in_is_confirmed()
    {
        var now = _clock.GetUtcNow();
        var family = new RefreshTokenFamily(_userId, [1], Stamp, null, isPersistent: false, now, now.AddHours(1), null, null);

        Assert.Throws<InvalidOperationException>(() => family.ConfirmBinding(now));
        Assert.False(family.NeedsDeviceProof);
    }

    [Fact]
    public async Task A_read_learns_of_an_ended_sign_in_at_once_on_its_server_and_within_seconds_on_another()
    {
        var id = (await SignInAsync()).SignIn!.Id;
        var here = await _store.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None);
        Assert.Equal(("Тестенко Тест", Stamp), (here?.FullName, here?.SecurityStamp));
        Assert.NotNull(await _otherServer.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));

        await _store.RevokeAsync(id);

        Assert.Null(await _store.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));
        Assert.Null(await _otherServer.FindStandingAsync(id, _userId, fresh: true, CancellationToken.None));
        Assert.NotNull(await _otherServer.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));
        _clock.Advance(SignInStandings.Lifetime);
        Assert.Null(await _otherServer.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));
    }

    [Fact]
    public async Task A_remembered_sign_in_is_its_owners_only_and_never_outlives_its_end()
    {
        var id = (await SignInAsync()).SignIn!.Id;
        _clock.Advance(TimeSpan.FromHours(1) - TimeSpan.FromSeconds(2));
        Assert.NotNull(await _store.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));
        Assert.Null(await _store.FindStandingAsync(id, Guid.CreateVersion7(), fresh: false, CancellationToken.None));

        _clock.Advance(TimeSpan.FromSeconds(2));
        Assert.Null(await _store.FindStandingAsync(id, _userId, fresh: false, CancellationToken.None));
    }

    [Fact]
    public async Task Sign_out_revokes_the_family_and_a_rebind_follows_the_requests_own_stamp()
    {
        var signedOut = await SignInAsync();
        await _store.RevokeAsync(signedOut.Token!);
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(signedOut.Token!)).Status);

        var current = await SignInAsync();
        var id = current.SignIn!.Id;

        // The password changed in this browser: the family follows the new stamp, the old stamp no longer matches.
        Assert.Equal(Stamp, await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        await ChangeAsync(static user => user.SecurityStamp = "STAMP-2");
        Assert.Null(await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        Assert.Equal(id, (await _store.RebindAsync(id, _userId, Stamp, "STAMP-2", CancellationToken.None))?.SignIn?.Id);
        Assert.Equal("STAMP-2", await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        Assert.Null(await _store.FindCurrentStampAsync(id, Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task A_confirmation_holds_ten_minutes_in_its_own_sign_in_only()
    {
        // Audit AUTH-01: the sign-in itself is the first confirmation, whatever keeps the session alive later is none.
        var signedIn = await SignInAsync();
        var id = signedIn.SignIn!.Id;
        Assert.True(await IsConfirmedAsync(id));
        _clock.Advance(RefreshTokenStore.ConfirmationLifetime - TimeSpan.FromSeconds(1));
        Assert.True(await IsConfirmedAsync(id));
        _clock.Advance(TimeSpan.FromSeconds(1));
        Assert.False(await IsConfirmedAsync(id));
        await RefreshAsync(signedIn.Token!);
        await _store.RecordActivityAsync(id, _userId, TimeSpan.Zero, CancellationToken.None);
        Assert.False(await IsConfirmedAsync(id));

        // Confirming one browser opens nothing to another, nor to somebody else.
        var elsewhere = (await SignInAsync()).SignIn!.Id;
        _clock.Advance(RefreshTokenStore.ConfirmationLifetime);
        Assert.True(await _store.ConfirmAsync(id, _userId, CancellationToken.None));
        Assert.True(await IsConfirmedAsync(id));
        Assert.False(await IsConfirmedAsync(elsewhere));
        Assert.False(await _store.IsConfirmedAsync(id, Guid.CreateVersion7(), CancellationToken.None));
        Assert.False(await _store.ConfirmAsync(elsewhere, Guid.CreateVersion7(), CancellationToken.None));

        // A sign-in that is over confirms nothing.
        await _store.RevokeAsync(id);
        Assert.False(await _store.ConfirmAsync(id, _userId, CancellationToken.None));
        Assert.False(await IsConfirmedAsync(id));
    }

    [Fact]
    public async Task A_family_begins_only_under_the_accounts_current_stamp()
    {
        // Review R1-Z01: the last gap of the sign-in, between its final check and the insert of the family.
        await ChangeAsync(static user => user.SecurityStamp = "STAMP-2");
        Assert.Null(await TrySignInAsync());

        await ChangeAsync(static user => (user.SecurityStamp, user.PasswordHash) = (Stamp, null));
        Assert.Null(await TrySignInAsync());

        await ChangeAsync(static user =>
        {
            user.PasswordHash = "hash";
            user.SetActive(false);
        });
        Assert.Null(await TrySignInAsync());
        Assert.Equal(0, await FamiliesAsync());

        await ChangeAsync(static user => user.SetActive(true));
        Assert.NotNull(await TrySignInAsync());
        Assert.Equal(1, await FamiliesAsync());
    }

    [Fact]
    public async Task A_family_waits_for_an_administrators_change_under_way_and_does_not_begin_after_it()
    {
        // The change holds the row of the account: the sign-in decides only once it is committed.
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        await using var transaction = await master.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await master.Users.Where(u => u.Id == _userId).ExecuteUpdateAsync(static s => s.SetProperty(static u => u.SecurityStamp, "STAMP-2"), TestContext.Current.CancellationToken);

        var signIn = TrySignInAsync();
        await Assert.ThrowsAsync<TimeoutException>(() => signIn.WaitAsync(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken));
        await transaction.CommitAsync(TestContext.Current.CancellationToken);

        Assert.Null(await signIn);
        Assert.Equal(0, await FamiliesAsync());
    }

    [Fact]
    public async Task A_family_is_bound_again_only_from_the_stamp_the_request_was_authenticated_under()
    {
        // Review R1-Z01: the family was bound to whatever stamp the account had.
        var id = (await SignInAsync()).SignIn!.Id;

        // An administrator's stamp is on the account, the request knows an older one of its own.
        await ChangeAsync(static user => user.SecurityStamp = "ADMINISTRATOR");
        Assert.Null(await _store.RebindAsync(id, _userId, Stamp, "STAMP-2", CancellationToken.None));
        Assert.Null(await _store.RebindAsync(id, _userId, "ADMINISTRATOR", "ADMINISTRATOR", CancellationToken.None));

        // The request's own change; and one that finds the family bound to the account's stamp already — by its own
        // transaction or a parallel request of the browser — goes on (review R1-A03: it was refused).
        await ChangeAsync(static user => user.SecurityStamp = "STAMP-2");
        Assert.NotNull(await _store.RebindAsync(id, _userId, Stamp, "STAMP-2", CancellationToken.None));
        Assert.NotNull(await _store.RebindAsync(id, _userId, Stamp, "STAMP-2", CancellationToken.None));

        // An administrator's stamp after that ends it again: the family is bound to another one.
        await ChangeAsync(static user => user.SecurityStamp = "ADMINISTRATOR-2");
        Assert.Null(await _store.RebindAsync(id, _userId, "STAMP-2", "STAMP-2", CancellationToken.None));
        Assert.Null(await _store.RebindAsync(id, _userId, "ADMINISTRATOR-2", "ADMINISTRATOR-2", CancellationToken.None));
        await ChangeAsync(static user => user.SecurityStamp = "STAMP-2");

        // A blocked account and one whose password was reset continue nothing.
        await ChangeAsync(static user => user.SetActive(false));
        Assert.Null(await _store.RebindAsync(id, _userId, "STAMP-2", "STAMP-2", CancellationToken.None));
        await ChangeAsync(static user =>
        {
            user.SetActive(true);
            user.PasswordHash = null;
        });
        Assert.Null(await _store.RebindAsync(id, _userId, "STAMP-2", "STAMP-2", CancellationToken.None));
        Assert.Equal("STAMP-2", await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
    }

    [Fact]
    public async Task Of_several_sign_ins_only_those_that_stand_are_found()
    {
        // Review PIPE-04: the regular check of the live connections asks about all of them at once.
        var ended = (await SignInAsync()).SignIn!.Id;
        var expired = (await SignInAsync()).SignIn!.Id;
        _clock.Advance(TimeSpan.FromMinutes(50));
        var standing = (await SignInAsync()).SignIn!.Id;
        await _otherServer.RevokeAsync(ended);
        _clock.Advance(TimeSpan.FromMinutes(11));
        Guid[] all = [ended, expired, standing, Guid.CreateVersion7()];

        Assert.Equal([standing], await _store.FindStandingIdsAsync(all, TestContext.Current.CancellationToken));

        await ChangeAsync(static user => user.SetActive(false));
        Assert.Empty(await _store.FindStandingIdsAsync(all, TestContext.Current.CancellationToken));
        await ChangeAsync(static user =>
        {
            user.SetActive(true);
            user.SecurityStamp = "STAMP-2";
        });
        Assert.Empty(await _store.FindStandingIdsAsync(all, TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Opens the store of a server: the same database and keys, a memory of its own.
    /// </summary>
    /// <param name="servers">The servers of the cabinet.</param>
    /// <returns>The store.</returns>
    private RefreshTokenStore Server(int servers = 1) => new(
        _services.GetRequiredService<IServiceScopeFactory>(),
        _keys,
        Options.Create(new SessionLifetimeOptions { IdleTimeout = TimeSpan.FromHours(1), AbsoluteLifetime = TimeSpan.FromHours(12) }),
        Options.Create(new JwtOptions { RefreshTokenReuseInterval = TimeSpan.FromSeconds(30) }),
        Options.Create(new OrganizationOptions { Servers = servers }),
        new SignInStandings(_clock),
        _clock,
        NullLogger<RefreshTokenStore>.Instance);

    /// <summary>
    /// Signs the test user in under the first stamp.
    /// </summary>
    /// <returns>The first refresh token, or <see langword="null"/> when the store refused.</returns>
    private Task<RefreshResult?> TrySignInAsync() => _store.CreateAsync(_userId, Stamp, "mfa", isPersistent: false, "127.0.0.1", "tests", null, CancellationToken.None);

    /// <summary>
    /// Signs the test user in.
    /// </summary>
    /// <returns>The first refresh token.</returns>
    private async Task<RefreshResult> SignInAsync()
    {
        var result = await TrySignInAsync();
        Assert.NotNull(result);
        return result;
    }

    /// <summary>
    /// Changes the account and saves it.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeAsync(Action<User> change)
    {
        await using var scope = _services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        change(await master.Users.SingleAsync(u => u.Id == _userId, TestContext.Current.CancellationToken));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Whether a sign-in of the test user was confirmed lately enough.
    /// </summary>
    /// <param name="id">The sign-in.</param>
    /// <returns>The result.</returns>
    private Task<bool> IsConfirmedAsync(Guid id) => _store.IsConfirmedAsync(id, _userId, CancellationToken.None);

    /// <summary>
    /// Presents a refresh token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The outcome.</returns>
    private Task<RefreshResult> RefreshAsync(string token) => _store.RefreshAsync(token, provenGeneration: null, "127.0.0.1", "tests", CancellationToken.None);

    /// <summary>
    /// Presents a refresh token at the address that takes proofs.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <param name="generation">The generation proved.</param>
    /// <returns>The outcome.</returns>
    private Task<RefreshResult> ProveAsync(string token, int generation) => _store.RefreshAsync(token, generation, "127.0.0.1", "tests", CancellationToken.None);

    /// <summary>
    /// Binds a sign-in to a device.
    /// </summary>
    /// <param name="id">The sign-in.</param>
    /// <param name="device">The device.</param>
    /// <returns>A task.</returns>
    private async Task BindAsync(Guid id, SoftwareDevice device)
    {
        await using var scope = _services.CreateAsyncScope();
        var now = _clock.GetUtcNow();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies
            .Where(f => f.Id == id)
            .ExecuteUpdateAsync(
                s => s.SetProperty(static f => f.BoundKey, device.PublicKey)
                    .SetProperty(static f => f.BoundAlgorithm, DeviceKeyAlgorithm.Es256)
                    .SetProperty(static f => f.BoundAt, now),
                TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Counts the stored families.
    /// </summary>
    /// <returns>The count.</returns>
    private async Task<int> FamiliesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.CountAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Runs something once right before a family is deleted, whatever way the statement is sent.
    /// </summary>
    private sealed class DeletionHook : DbCommandInterceptor
    {
        /// <summary>
        /// What to run, until it ran.
        /// </summary>
        private Func<Task>? _action;

        /// <summary>
        /// Sets what to run.
        /// </summary>
        /// <param name="action">What to run.</param>
        public void Before(Func<Task> action) => _action = action;

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            await RunAsync(command);
            return await base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }

        /// <inheritdoc />
        public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            await RunAsync(command);
            return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        /// <summary>
        /// Runs the action when the statement deletes a family.
        /// </summary>
        /// <param name="command">The statement.</param>
        /// <returns>A task.</returns>
        private async Task RunAsync(DbCommand command)
        {
            ArgumentNullException.ThrowIfNull(command);
            if (_action is { } action && command.CommandText.Contains("DELETE FROM refresh_token_families", StringComparison.Ordinal))
            {
                _action = null;
                await action();
            }
        }
    }
}
