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

        var started = (await activation.StartAsync("  New.User@Example.com ", null, TestContext.Current.CancellationToken)).Ok();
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

        var unknown = (await activation.StartAsync("nobody@example.com", null, TestContext.Current.CancellationToken)).Ok();
        var activated = (await activation.StartAsync("active@example.com", null, TestContext.Current.CancellationToken)).Ok();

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
        var flow = activation.ReadTicket((await activation.StartAsync("guess@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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

        var first = (await activation.StartAsync("resend@example.com", null, TestContext.Current.CancellationToken)).Ok();
        _clock.Advance(TimeSpan.FromSeconds(20));

        // During the pause the same browser keeps its request (and its nonce) and no second e-mail goes out.
        var again = (await activation.StartAsync("resend@example.com", activation.ReadTicket(first.Ticket), TestContext.Current.CancellationToken)).Ok();
        Assert.Single(_emails.Sent);
        Assert.Equal(activation.ReadTicket(first.Ticket), activation.ReadTicket(again.Ticket));
        Assert.InRange(again.Status.ResendAfterSeconds, 39, 40);

        _clock.Advance(TimeSpan.FromSeconds(41));
        var second = (await activation.StartAsync("resend@example.com", null, TestContext.Current.CancellationToken)).Ok();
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
            Assert.True((await activation.StartAsync("flood@example.com", null, TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        // While the last code can still be entered, another browser gets a request that code opens, but no new code.
        var other = (await activation.StartAsync("flood@example.com", null, TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(55 * 60, other.Status.ResendAfterSeconds);
        Assert.Equal(6, await CountChallengesAsync());

        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("too_many_codes", (await activation.StartAsync("flood@example.com", null, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Only_the_browser_that_entered_the_code_chooses_the_password()
    {
        await CreateUserAsync("owner@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        // A ticket of the owner's request in another browser (a copied cookie): the same request, another nonce.
        var owner = activation.ReadTicket((await activation.StartAsync("owner@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var other = owner with { Nonce = "another-browser" };

        Assert.True((await activation.VerifyAsync(owner, CodeIn(Assert.Single(_emails.Sent)), TestContext.Current.CancellationToken)).IsSuccess);

        // The other browser neither sees the password step nor can take it.
        Assert.Equal(ActivationStage.Expired, (await activation.GetStatusAsync(other, TestContext.Current.CancellationToken)).Stage);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(other, CodeIn(_emails.Sent[0]), TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(other, Password, TestContext.Current.CancellationToken)).Error?.Code);

        Assert.True((await activation.CompleteAsync(owner, Password, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task Wrong_codes_of_one_account_add_up_across_requests_and_pause_it_for_a_while()
    {
        var user = await CreateUserAsync("patient@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var limits = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        var perCode = limits.MaxFailedAttempts;
        var requests = limits.MaxFailedAttemptsPerAccount / perCode;

        for (var request = 0; request < requests; request++)
        {
            var flow = activation.ReadTicket((await activation.StartAsync("patient@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
            var wrong = CodeIn(_emails.Sent[^1]) == "000000" ? "111111" : "000000";
            for (var attempt = 0; attempt < perCode; attempt++)
            {
                Assert.False((await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).IsSuccess);
            }

            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        // During the pause the account answers like an unknown address: no codes, nothing a code could open.
        var sent = _emails.Sent.Count;
        var locked = activation.ReadTicket((await activation.StartAsync("patient@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        Assert.Equal(sent, _emails.Sent.Count);
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(locked, "123456", TestContext.Current.CancellationToken)).Error?.Code);
        await using (var admin = _services.CreateAsyncScope())
        {
            var stored = await admin.ServiceProvider.GetRequiredService<MasterDbContext>().Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
            Assert.Equal(limits.MaxFailedAttemptsPerAccount, stored.ActivationFailures);
            Assert.NotNull(stored.ActivationPausedUntil);
        }

        // The pause ends by itself: a stranger who types wrong codes only delays the owner, never locks them out.
        _clock.Advance(limits.FirstAccountPause);
        await using var later = _services.CreateAsyncScope();
        await later.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("patient@example.com", null, TestContext.Current.CancellationToken);
        Assert.Equal(sent + 1, _emails.Sent.Count);
    }

    [Fact]
    public async Task Two_requests_for_a_code_at_the_same_moment_send_one_code()
    {
        await CreateUserAsync("twice@example.com");

        var starts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("twice@example.com", null, TestContext.Current.CancellationToken)).IsSuccess;
        });

        Assert.All(await Task.WhenAll(starts), Assert.True);
        Assert.Single(_emails.Sent);

        // The second request is another browser's: a request of its own, no second code.
        await using var check = _services.CreateAsyncScope();
        var challenges = await check.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.ToListAsync(TestContext.Current.CancellationToken);
        Assert.Single(challenges, static c => !c.ForOtherBrowser && c.UserId is not null);
        Assert.Single(challenges, static c => c.ForOtherBrowser && c.UserId is null);
    }

    [Fact]
    public async Task Another_browser_gets_a_request_of_its_own_and_cannot_use_up_the_owners_code()
    {
        // Review R1-N01: a stranger asking for the same address during the pause got a ticket to the owner's request and
        // could spend its attempts. Now its request counts attempts of its own (and of the account), never the owner's.
        await CreateUserAsync("mine@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var owner = (await activation.StartAsync("mine@example.com", null, TestContext.Current.CancellationToken)).Ok();
        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";
        _clock.Advance(TimeSpan.FromSeconds(10));

        var stranger = (await activation.StartAsync("mine@example.com", null, TestContext.Current.CancellationToken)).Ok();
        var strangerFlow = activation.ReadTicket(stranger.Ticket)!;
        Assert.NotEqual(activation.ReadTicket(owner.Ticket)!.ChallengeId, strangerFlow.ChallengeId);
        Assert.Equal(ActivationStage.Code, stranger.Status.Stage);
        Assert.Equal(50, stranger.Status.ResendAfterSeconds);
        Assert.Single(_emails.Sent);

        // The same answers as any request: four wrong codes, then the fifth ends it — the right one too.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(strangerFlow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        }

        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(strangerFlow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(strangerFlow, code, TestContext.Current.CancellationToken)).Error?.Code);

        // The stranger asking again gets no fresh attempts (its request is used up: a new one, within the hourly limit
        // of other browsers); the owner's request kept every attempt and its code still works.
        var asksAgain = (await activation.StartAsync("mine@example.com", strangerFlow, TestContext.Current.CancellationToken)).Ok();
        Assert.NotEqual(strangerFlow.ChallengeId, activation.ReadTicket(asksAgain.Ticket)!.ChallengeId);
        Assert.Equal(5, (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync("mine@example.com"))!.ActivationFailures);
        Assert.True((await activation.VerifyAsync(activation.ReadTicket(owner.Ticket)!, code, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task The_owner_who_asks_second_is_never_stuck_in_a_request_no_code_opens()
    {
        // Review R1-Q04: someone else (or the owner's other device) asked first; the owner's browser asking within the
        // pause got a request no code matched, while the e-mail held the code of the first one.
        await CreateUserAsync("second@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var first = activation.ReadTicket((await activation.StartAsync("second@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        _clock.Advance(TimeSpan.FromSeconds(5));
        var owner = activation.ReadTicket((await activation.StartAsync("second@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));

        // The owner types the code from the e-mail into the browser that asked second: it opens the password step there.
        var verified = await activation.VerifyAsync(owner, $"{code[..3]}-{code[3..]}", TestContext.Current.CancellationToken);
        Assert.True(verified.IsSuccess);
        Assert.Equal(ActivationStage.Password, (await activation.GetStatusAsync(owner, TestContext.Current.CancellationToken)).Stage);

        // The code is spent: the browser that asked first can no longer use it.
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(first, code, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(first, Password, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.True((await activation.CompleteAsync(owner, Password, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task A_request_of_another_browser_follows_the_newest_code()
    {
        await CreateUserAsync("follows@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        await activation.StartAsync("follows@example.com", null, TestContext.Current.CancellationToken);
        var other = activation.ReadTicket((await activation.StartAsync("follows@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var oldCode = CodeIn(Assert.Single(_emails.Sent));

        // A newer code (asked for from a third browser) replaces the old one there too.
        _clock.Advance(TimeSpan.FromMinutes(2));
        var third = activation.ReadTicket((await activation.StartAsync("follows@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var newCode = CodeIn(_emails.Sent[^1]);
        if (oldCode != newCode)
        {
            Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(other, oldCode, TestContext.Current.CancellationToken)).Error?.Code);
        }

        Assert.True((await activation.VerifyAsync(other, newCode, TestContext.Current.CancellationToken)).IsSuccess);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(third, newCode, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task A_request_of_another_browser_opens_nothing_once_the_code_expired()
    {
        await CreateUserAsync("late@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        await activation.StartAsync("late@example.com", null, TestContext.Current.CancellationToken);
        var other = activation.ReadTicket((await activation.StartAsync("late@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));

        _clock.Advance(TimeSpan.FromMinutes(10) + TimeSpan.FromSeconds(1));
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.VerifyAsync(other, code, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Wrong_codes_typed_at_once_in_the_requests_of_several_browsers_are_all_counted()
    {
        // The account's count is changed by every browser's request: parallel failures collide on its row and are retried.
        var user = await CreateUserAsync("crowded@example.com");
        var flows = new List<ActivationFlow>();
        string code;
        await using (var start = _services.CreateAsyncScope())
        {
            var activation = start.ServiceProvider.GetRequiredService<AccountActivationService>();
            await activation.StartAsync("crowded@example.com", null, TestContext.Current.CancellationToken);
            for (var i = 0; i < 4; i++)
            {
                flows.Add(activation.ReadTicket((await activation.StartAsync("crowded@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!);
            }

            code = CodeIn(Assert.Single(_emails.Sent));
        }

        var wrong = code == "000000" ? "111111" : "000000";
        using var gate = new Barrier(flows.Count);
        var guesses = flows.Select(flow => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            gate.SignalAndWait(TestContext.Current.CancellationToken);
            return (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code;
        }));
        var answers = await Task.WhenAll(guesses);

        Assert.All(answers, static a => Assert.Equal(AccountActivationService.InvalidCode, a));
        await using var check = _services.CreateAsyncScope();
        var stored = await check.ServiceProvider.GetRequiredService<MasterDbContext>().Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
        Assert.Equal(flows.Count, stored.ActivationFailures);
    }

    [Fact]
    public async Task Other_browsers_get_only_a_few_requests_an_hour()
    {
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var limits = scope.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        Assert.True((await activation.StartAsync("crowd@example.com", null, TestContext.Current.CancellationToken)).IsSuccess);
        for (var i = 0; i < limits.MaxOtherBrowsersPerHour; i++)
        {
            Assert.True((await activation.StartAsync("crowd@example.com", null, TestContext.Current.CancellationToken)).IsSuccess);
        }

        Assert.Equal("too_many_codes", (await activation.StartAsync("crowd@example.com", null, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(limits.MaxOtherBrowsersPerHour + 1, await CountChallengesAsync());
    }

    [Fact]
    public async Task The_pause_begins_with_the_answer_of_any_wrong_code()
    {
        // Review R1-T04: the wrong code that started the pause answered "expired" while an address without an account
        // still answered "wrong, N attempts left" — the moment told the account apart. Both addresses go through the same
        // steps: 4, 5, 4 and then 2 wrong codes (the 15th starts the pause in the middle of a request).
        await CreateUserAsync("waiting@example.com");
        var answers = new Dictionary<string, List<string>>();
        foreach (var address in new[] { "waiting@example.com", "nobody.waits@example.com" })
        {
            var seen = answers[address] = [];
            foreach (var count in new[] { 4, 5, 4, 2 })
            {
                await using var scope = _services.CreateAsyncScope();
                var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
                var flow = activation.ReadTicket((await activation.StartAsync(address, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
                for (var i = 0; i < count; i++)
                {
                    var error = (await activation.VerifyAsync(flow, "000000", TestContext.Current.CancellationToken)).Error!;
                    seen.Add($"{error.Code}: {error.Message}");
                }

                _clock.Advance(TimeSpan.FromMinutes(2));
            }

            // During the pause the right code of a request made before it opens nothing either.
            await using (var paused = _services.CreateAsyncScope())
            {
                var activation = paused.ServiceProvider.GetRequiredService<AccountActivationService>();
                var flow = activation.ReadTicket((await activation.StartAsync(address, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
                var error = (await activation.VerifyAsync(flow, "111111", TestContext.Current.CancellationToken)).Error!;
                seen.Add($"{error.Code}: {error.Message}");
            }

            _clock.Advance(TimeSpan.FromHours(2));
        }

        Assert.Equal(answers["nobody.waits@example.com"], answers["waiting@example.com"]);
        await using var check = _services.CreateAsyncScope();
        var user = (await check.ServiceProvider.GetRequiredService<UserManager<User>>().FindByEmailAsync("waiting@example.com"))!;
        Assert.Equal(15, user.ActivationFailures);
        Assert.NotNull(user.ActivationPausedUntil);
    }

    [Fact]
    public async Task After_the_ceiling_the_account_gets_long_codes_that_strangers_cannot_end()
    {
        // Review R1-T02: the pauses alone allowed about fifteen guesses a day forever. Review R1-N01: blocking the account
        // at the ceiling until an administrator acted let anyone who knows the address lock the owner out.
        var user = await CreateUserAsync("ceiling@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        var wrongCodes = 0;
        while (wrongCodes < limits.MaxFailedAttemptsInTotal)
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            var sent = _emails.Sent.Count;
            var flow = activation.ReadTicket((await activation.StartAsync("ceiling@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
            Assert.Equal(sent + 1, _emails.Sent.Count);
            var wrong = CodeIn(_emails.Sent[^1]) == "000000" ? "111111" : "000000";
            for (var i = 0; i < limits.MaxFailedAttempts; i++, wrongCodes++)
            {
                Assert.False((await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).IsSuccess);
            }

            // Every pause is waited out (and the hourly limit with it).
            _clock.Advance(limits.LongestAccountPause + TimeSpan.FromMinutes(1));
        }

        // From now on every code is long, and wrong codes pause nothing: the owner always gets the next code at once.
        for (var round = 0; round < 3; round++)
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            var sent = _emails.Sent.Count;
            var flow = activation.ReadTicket((await activation.StartAsync("ceiling@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
            Assert.Equal(sent + 1, _emails.Sent.Count);
            Assert.Empty(SixDigits().Matches(_emails.Sent[^1].Text));
            Assert.Matches(LongCode(), _emails.Sent[^1].Text);
            for (var i = 0; i < limits.MaxFailedAttempts; i++)
            {
                Assert.False((await activation.VerifyAsync(flow, "0000-0000-0000", TestContext.Current.CancellationToken)).IsSuccess);
            }

            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        await using (var check = _services.CreateAsyncScope())
        {
            var stored = await check.ServiceProvider.GetRequiredService<MasterDbContext>().Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
            Assert.True(stored.LongActivationCodes);
            Assert.Null(stored.ActivationPausedUntil);
            Assert.Equal(limits.MaxFailedAttemptsInTotal + (3 * limits.MaxFailedAttempts), stored.ActivationFailures);
        }

        // The long code opens the password step, typed in lower case and with spaces too.
        _clock.Advance(TimeSpan.FromHours(1));
        await using var owner = _services.CreateAsyncScope();
        var ownerActivation = owner.ServiceProvider.GetRequiredService<AccountActivationService>();
        var ownerFlow = ownerActivation.ReadTicket((await ownerActivation.StartAsync("ceiling@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var longCode = LongCode().Match(_emails.Sent[^1].Text).Value;
        Assert.True((await ownerActivation.VerifyAsync(ownerFlow, longCode.Replace('-', ' ').ToLowerInvariant(), TestContext.Current.CancellationToken)).IsSuccess);
        Assert.True((await ownerActivation.CompleteAsync(ownerFlow, Password, TestContext.Current.CancellationToken)).IsSuccess);
        var activated = await owner.ServiceProvider.GetRequiredService<MasterDbContext>().Users.AsNoTracking().SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
        Assert.False(activated.LongActivationCodes);
        Assert.Equal(0, activated.ActivationFailures);
    }

    [Fact]
    public async Task A_six_digit_code_sent_before_the_ceiling_opens_nothing_after_it()
    {
        var user = await CreateUserAsync("edge@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        await using (var setup = _services.CreateAsyncScope())
        {
            var db = setup.ServiceProvider.GetRequiredService<MasterDbContext>();
            var stored = await db.Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
            var past = _clock.GetUtcNow().AddDays(-2);
            for (var i = 1; i < limits.MaxFailedAttemptsInTotal; i++)
            {
                stored.RecordActivationFailure(past, limits.MaxFailedAttemptsPerAccount, limits.MaxFailedAttemptsInTotal, limits.FirstAccountPause, limits.LongestAccountPause);
            }

            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var flow = activation.ReadTicket((await activation.StartAsync("edge@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";

        // The last wrong code before the ceiling: from now on a six-digit code matches nothing, not even the right one.
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, code, TestContext.Current.CancellationToken)).Error?.Code);

        _clock.Advance(TimeSpan.FromMinutes(2));
        var next = activation.ReadTicket((await activation.StartAsync("edge@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        Assert.Equal(2, _emails.Sent.Count);
        Assert.True((await activation.VerifyAsync(next, LongCode().Match(_emails.Sent[^1].Text).Value, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task Every_spelling_that_finds_the_account_shares_its_limits()
    {
        // Review R1-T03: the long s (U+017F) stays itself in lower case but finds the account of "s" in Identity, which
        // compares upper case; hashed in lower case it was another address with limits of its own. (A decomposed accent
        // never gets this far: the address check refuses it.)
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        for (var i = 0; i < 5; i++)
        {
            var spelling = i % 2 == 0 ? "\u017Fam@example.com" : "Sam@example.com";
            Assert.True((await activation.StartAsync(spelling, null, TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        // While the last code is open another browser gets a request of its own that follows it (review R1-Q04); once it
        // expired, the hour's limit of every spelling together answers.
        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal("too_many_codes", (await activation.StartAsync("SAM@EXAMPLE.COM", null, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Parallel_wrong_codes_are_all_counted_and_never_exceed_the_limit()
    {
        // Review M29: wrong codes entered at the same moment collide on the request's row version; each is counted after
        // a reload, the account's count follows the request's, and none gets past the limit.
        var user = await CreateUserAsync("parallel@example.com");
        ActivationFlow flow;
        await using (var start = _services.CreateAsyncScope())
        {
            var activation = start.ServiceProvider.GetRequiredService<AccountActivationService>();
            flow = activation.ReadTicket((await activation.StartAsync("parallel@example.com", null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        }

        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";
        using var gate = new Barrier(12);
        var guesses = Enumerable.Range(0, 12).Select(_ => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            gate.SignalAndWait(TestContext.Current.CancellationToken);
            return (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code;
        }));
        var answers = await Task.WhenAll(guesses);

        Assert.All(answers, static a => Assert.Contains(a, new[] { AccountActivationService.InvalidCode, AccountActivationService.ExpiredCode }));
        Assert.True(answers.Count(static a => a == AccountActivationService.InvalidCode) <= 4);
        await using var check = _services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<MasterDbContext>();
        var challenge = await db.ActivationChallenges.SingleAsync(c => c.Id == flow.ChallengeId, TestContext.Current.CancellationToken);
        var stored = await db.Users.SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
        Assert.Equal(5, challenge.FailedAttempts);
        Assert.Equal(challenge.FailedAttempts, stored.ActivationFailures);

        // The limit is reached: the right code opens nothing.
        await using var late = _services.CreateAsyncScope();
        Assert.Equal(AccountActivationService.ExpiredCode, (await late.ServiceProvider.GetRequiredService<AccountActivationService>().VerifyAsync(flow, code, TestContext.Current.CancellationToken)).Error?.Code);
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
    /// Matches a long code as the e-mail shows it: three groups of four letters and digits.
    /// </summary>
    /// <returns>The regular expression.</returns>
    [GeneratedRegex("(?<![0-9A-Z])[0-9A-Z]{4}-[0-9A-Z]{4}-[0-9A-Z]{4}(?![0-9A-Z])")]
    private static partial Regex LongCode();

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
