using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.UnitTests.Platform.Infrastructure.Identity;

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
    /// The store under test.
    /// </summary>
    private readonly RefreshTokenStore _store;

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
            .AddScoped(_ => new MasterDbContext(database.MasterOptions))
            .BuildServiceProvider();
        using (var master = new MasterDbContext(database.MasterOptions))
        {
            var user = new User($"{Guid.NewGuid():N}@example.com", "Тестенко", "Тест", null) { SecurityStamp = Stamp, PasswordHash = "hash" };
            master.Users.Add(user);
            master.SaveChanges();
            _userId = user.Id;
        }

        _store = new RefreshTokenStore(
            _services.GetRequiredService<IServiceScopeFactory>(),
            new EphemeralDataProtectionProvider(),
            Options.Create(new SessionLifetimeOptions { IdleTimeout = TimeSpan.FromHours(1), AbsoluteLifetime = TimeSpan.FromHours(12) }),
            Options.Create(new JwtOptions { RefreshTokenReuseInterval = TimeSpan.FromSeconds(30) }),
            _clock,
            NullLogger<RefreshTokenStore>.Instance);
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
    public async Task A_family_ends_after_the_idle_timeout_and_never_outlives_the_absolute_lifetime()
    {
        var idle = await SignInAsync();
        _clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(idle.Token!)).Status);

        var active = await SignInAsync();
        var signedInAt = _clock.GetUtcNow();
        var token = active.Token!;
        RefreshResult last = active;
        for (var i = 0; i < 26; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(30));
            last = await RefreshAsync(token);
            if (last.Status != RefreshStatus.Refreshed)
            {
                break;
            }

            Assert.True(last.ExpiresAt <= signedInAt.AddHours(12));
            token = last.Token!;
        }

        Assert.Equal(RefreshStatus.Invalid, last.Status);
    }

    [Fact]
    public async Task Sign_out_revokes_the_family_and_a_rebind_follows_the_requests_own_stamp()
    {
        var signedOut = await SignInAsync();
        await _store.RevokeAsync(signedOut.Token!, CancellationToken.None);
        Assert.Equal(RefreshStatus.Invalid, (await RefreshAsync(signedOut.Token!)).Status);

        var current = await SignInAsync();
        var id = current.SignIn!.Id;
        Assert.True(await _store.IsAliveAsync(id, _userId, Stamp, CancellationToken.None));

        // The password changed in this browser: the family follows the new stamp, the old stamp no longer matches.
        Assert.Equal(Stamp, await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        await ChangeAsync(static user => user.SecurityStamp = "STAMP-2");
        Assert.Null(await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        Assert.Equal(id, (await _store.RebindAsync(id, _userId, Stamp, "STAMP-2", CancellationToken.None))?.SignIn?.Id);
        Assert.Equal("STAMP-2", await _store.FindCurrentStampAsync(id, _userId, CancellationToken.None));
        Assert.True(await _store.IsAliveAsync(id, _userId, "STAMP-2", CancellationToken.None));
        Assert.False(await _store.IsAliveAsync(id, _userId, Stamp, CancellationToken.None));
        Assert.False(await _store.IsAliveAsync(id, Guid.CreateVersion7(), "STAMP-2", CancellationToken.None));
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
        Assert.True(await _store.IsAliveAsync(id, _userId, "STAMP-2", CancellationToken.None));
    }

    /// <summary>
    /// Signs the test user in under the first stamp.
    /// </summary>
    /// <returns>The first refresh token, or <see langword="null"/> when the store refused.</returns>
    private Task<RefreshResult?> TrySignInAsync() => _store.CreateAsync(_userId, Stamp, "mfa", isPersistent: false, "127.0.0.1", "tests", CancellationToken.None);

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
    /// Presents a refresh token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The outcome.</returns>
    private Task<RefreshResult> RefreshAsync(string token) => _store.RefreshAsync(token, "127.0.0.1", CancellationToken.None);

    /// <summary>
    /// Counts the stored families.
    /// </summary>
    /// <returns>The count.</returns>
    private async Task<int> FamiliesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().RefreshTokenFamilies.CountAsync(TestContext.Current.CancellationToken);
    }
}
