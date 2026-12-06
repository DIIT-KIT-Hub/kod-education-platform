using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Dtos;
using ODC.Modules.Identity.Auth.Activation.Options;
using ODC.Modules.Identity.Auth.Activation.Persistence;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;

namespace ODC.UnitTests.Modules.Identity;

/// <summary>
/// Account activation: one-time codes by e-mail, limits, no account enumeration — on PostgreSQL, whose transactions and
/// advisory locks keep the codes of one address one at a time (the in-memory provider ignores both).
/// </summary>
public sealed partial class AccountActivationTests : IClassFixture<PostgresDatabase>, IAsyncDisposable
{
    /// <summary>
    /// A password that satisfies the default Identity policy.
    /// </summary>
    private const string Password = "Correct-Horse-Battery-9";

    /// <summary>
    /// The clock of the test.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 11, 7, 9, 0, 0, TimeSpan.Zero));

    /// <summary>
    /// The e-mails sent during the test.
    /// </summary>
    private readonly TwoOrganizations.RecordedEmails _emails = new();

    /// <summary>
    /// The service provider of the test.
    /// </summary>
    private readonly ServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountActivationTests"/> class on emptied test databases.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public AccountActivationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => new MasterDbContext(database.MasterOptions));
        services.AddIdentityCore<User>(static options => options.User.RequireUniqueEmail = true)
            .AddRoles<Role>()
            .AddEntityFrameworkStores<MasterDbContext>();
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddSingleton<IEmailOutbox>(_emails);
        services.AddSingleton<IAuditLogger, SilentAudit>();
        services.AddSingleton<TimeProvider>(_clock);
        services.Configure<EmailOptions>(static options => options.SiteUrl = "https://odc.test");
        services.Configure<ActivationOptions>(static options => options.MinimumRequestDuration = TimeSpan.Zero);
        services.AddScoped<AccountActivationService>();
        _services = services.BuildServiceProvider();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services.DisposeAsync();

    [Fact]
    public async Task Owner_proves_the_email_and_chooses_the_first_password()
    {
        var user = await CreateUserAsync("new.user@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        var started = (await activation.StartAsync("  New.User@Example.com ", TestContext.Current.CancellationToken)).Ok();
        var flow = activation.ReadTicket(started.Ticket)!;
        Assert.Equal(ActivationStage.Code, started.Status.Stage);
        Assert.Equal("new.user@example.com", flow.Email);

        var email = Assert.Single(_emails.Sent);
        Assert.Equal("new.user@example.com", email.To);
        var code = CodeIn(email);
        Assert.DoesNotContain(code, email.Subject, StringComparison.Ordinal);

        var verified = (await activation.VerifyAsync(flow, $"{code[..3]} {code[3..]}", TestContext.Current.CancellationToken)).Ok();
        Assert.False(verified.HasAuthenticator);
        Assert.Equal(ActivationStage.Password, (await activation.GetStatusAsync(flow, TestContext.Current.CancellationToken)).Stage);

        var activated = (await activation.CompleteAsync(flow, Password, TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(user.Id, activated.Id);
        Assert.False(activated.AwaitsActivation);
        Assert.True(activated.EmailConfirmed);

        // The activation is used up: the same browser cannot set a password again.
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(flow, "Another-Password-77", TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Addresses_without_an_account_waiting_for_activation_get_the_same_answer_but_no_email()
    {
        var active = await CreateUserAsync("active@example.com");
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        await users.AddPasswordAsync((await users.FindByIdAsync(active.Id.ToString()))!, Password);
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        var unknown = (await activation.StartAsync("nobody@example.com", TestContext.Current.CancellationToken)).Ok();
        var activated = (await activation.StartAsync("active@example.com", TestContext.Current.CancellationToken)).Ok();

        Assert.Empty(_emails.Sent);
        Assert.Equal(ActivationStage.Code, unknown.Status.Stage);
        Assert.Equal(unknown.Status.ResendAfterSeconds, activated.Status.ResendAfterSeconds);

        // No code can open the password step of an address without an eligible account.
        var flow = activation.ReadTicket(unknown.Ticket)!;
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, "123456", TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Too_many_wrong_codes_end_the_code_even_for_the_right_one()
    {
        await CreateUserAsync("guess@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var flow = activation.ReadTicket((await activation.StartAsync("guess@example.com", TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";

        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        }

        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(flow, code, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Codes_expire_and_only_the_newest_one_works()
    {
        await CreateUserAsync("resend@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        var first = (await activation.StartAsync("resend@example.com", TestContext.Current.CancellationToken)).Ok();
        _clock.Advance(TimeSpan.FromSeconds(20));

        // During the pause the same request is returned and no second e-mail goes out.
        var again = (await activation.StartAsync("resend@example.com", TestContext.Current.CancellationToken)).Ok();
        Assert.Single(_emails.Sent);
        Assert.Equal(activation.ReadTicket(first.Ticket)!.ChallengeId, activation.ReadTicket(again.Ticket)!.ChallengeId);
        Assert.InRange(again.Status.ResendAfterSeconds, 39, 40);

        _clock.Advance(TimeSpan.FromSeconds(41));
        var second = (await activation.StartAsync("resend@example.com", TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(2, _emails.Sent.Count);
        var oldCode = CodeIn(_emails.Sent[0]);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(activation.ReadTicket(first.Ticket)!, oldCode, TestContext.Current.CancellationToken)).Error?.Code);

        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(activation.ReadTicket(second.Ticket)!, CodeIn(_emails.Sent[1]), TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task An_address_can_request_only_a_few_codes_per_hour()
    {
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        for (var i = 0; i < 5; i++)
        {
            Assert.True((await activation.StartAsync("flood@example.com", TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Equal("too_many_codes", (await activation.StartAsync("flood@example.com", TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Only_the_browser_that_entered_the_code_chooses_the_password()
    {
        await CreateUserAsync("owner@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        // Another browser asks for the same address during the pause and gets the same request with a nonce of its own.
        var owner = activation.ReadTicket((await activation.StartAsync("owner@example.com", TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var other = activation.ReadTicket((await activation.StartAsync("owner@example.com", TestContext.Current.CancellationToken)).Ok().Ticket)!;
        Assert.Equal(owner.ChallengeId, other.ChallengeId);
        Assert.NotEqual(owner.Nonce, other.Nonce);

        Assert.True((await activation.VerifyAsync(owner, CodeIn(Assert.Single(_emails.Sent)), TestContext.Current.CancellationToken)).IsSuccess);

        // The other browser neither sees the password step nor can take it.
        Assert.Equal(ActivationStage.Expired, (await activation.GetStatusAsync(other, TestContext.Current.CancellationToken)).Stage);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(other, CodeIn(_emails.Sent[0]), TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(other, Password, TestContext.Current.CancellationToken)).Error?.Code);

        Assert.True((await activation.CompleteAsync(owner, Password, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task Wrong_codes_of_one_account_add_up_across_requests_until_an_administrator_invites_it_again()
    {
        var user = await CreateUserAsync("patient@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var limits = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        var perCode = limits.MaxFailedAttempts;
        var requests = limits.MaxFailedAttemptsPerAccount / perCode;

        for (var request = 0; request < requests; request++)
        {
            var flow = activation.ReadTicket((await activation.StartAsync("patient@example.com", TestContext.Current.CancellationToken)).Ok().Ticket)!;
            var wrong = CodeIn(_emails.Sent[^1]) == "000000" ? "111111" : "000000";
            for (var attempt = 0; attempt < perCode; attempt++)
            {
                Assert.False((await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).IsSuccess);
            }

            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        // The account answers like an unknown address now: no more codes, nothing a code could open.
        var sent = _emails.Sent.Count;
        var locked = activation.ReadTicket((await activation.StartAsync("patient@example.com", TestContext.Current.CancellationToken)).Ok().Ticket)!;
        Assert.Equal(sent, _emails.Sent.Count);
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(locked, "123456", TestContext.Current.CancellationToken)).Error?.Code);

        // A new invitation (an administrator's password reset) gives the account its codes back.
        await using (var admin = _services.CreateAsyncScope())
        {
            var db = admin.ServiceProvider.GetRequiredService<MasterDbContext>();
            var stored = await db.Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
            Assert.Equal(limits.MaxFailedAttemptsPerAccount, stored.ActivationFailures);
            stored.ResetActivationFailures();
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        _clock.Advance(TimeSpan.FromMinutes(2));
        await using var later = _services.CreateAsyncScope();
        await later.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("patient@example.com", TestContext.Current.CancellationToken);
        Assert.Equal(sent + 1, _emails.Sent.Count);
    }

    [Fact]
    public async Task Two_requests_for_a_code_at_the_same_moment_send_one_code()
    {
        await CreateUserAsync("twice@example.com");

        var starts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("twice@example.com", TestContext.Current.CancellationToken)).IsSuccess;
        });

        Assert.All(await Task.WhenAll(starts), Assert.True);
        Assert.Single(_emails.Sent);
        await using var check = _services.CreateAsyncScope();
        Assert.Single(await check.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Tampered_or_foreign_tickets_are_rejected()
    {
        using var scope = _services.CreateScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        Assert.Null(activation.ReadTicket(null));
        Assert.Null(activation.ReadTicket("not-a-ticket"));
        Assert.Null(activation.ReadTicket(Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public async Task Requests_older_than_a_day_are_swept_at_the_start_and_every_hour()
    {
        var now = _clock.GetUtcNow();
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
            db.Set<ActivationChallenge>().AddRange(
                new ActivationChallenge(new string('a', 64), null, [1], now.AddHours(-25), now.AddHours(-25).AddMinutes(10)),
                new ActivationChallenge(new string('b', 64), null, [2], now.AddHours(-23), now.AddHours(-23).AddMinutes(10)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        using var cleanup = new ActivationCleanupService(_services.GetRequiredService<IServiceScopeFactory>(), _clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<ActivationCleanupService>.Instance);
        await cleanup.StartAsync(TestContext.Current.CancellationToken);
        await Eventually.UntilAsync(async () => await CountChallengesAsync() == 1, TimeSpan.FromSeconds(10), "the request of yesterday swept at the start");

        _clock.Advance(TimeSpan.FromHours(1));
        await Eventually.UntilAsync(async () => await CountChallengesAsync() == 0, TimeSpan.FromSeconds(10), "the other one swept an hour later");
        await cleanup.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Finds the six-digit code in an e-mail.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The code.</returns>
    private static string CodeIn(EmailMessage email) => SixDigits().Match(email.Text).Value;

    /// <summary>
    /// Matches six digits standing alone.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex(@"(?<!\d)\d{6}(?!\d)")]
    private static partial Regex SixDigits();

    /// <summary>
    /// Counts the activation requests in the master database.
    /// </summary>
    /// <returns>The number of requests.</returns>
    private async Task<int> CountChallengesAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Set<ActivationChallenge>().CountAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Creates an account waiting for activation.
    /// </summary>
    /// <param name="email">The e-mail.</param>
    /// <returns>The user.</returns>
    private async Task<User> CreateUserAsync(string email)
    {
        await using var scope = _services.CreateAsyncScope();
        var user = new User(email, "Тестенко", "Тест", null);
        var result = await scope.ServiceProvider.GetRequiredService<UserManager<User>>().CreateAsync(user);
        Assert.True(result.Succeeded);
        Assert.True(user.AwaitsActivation);
        return user;
    }

    /// <summary>
    /// An audit logger that records nothing.
    /// </summary>
    private sealed class SilentAudit : IAuditLogger
    {
        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
        {
        }

        /// <inheritdoc />
        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
