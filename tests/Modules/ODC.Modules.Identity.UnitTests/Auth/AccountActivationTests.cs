using System.Collections.Concurrent;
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
using ODC.Modules.Identity.Auth.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Identity.UnitTests.Auth;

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
    /// The encryption of the test, counting how often a stored code is decrypted (compared).
    /// </summary>
    private readonly CountingProtection _protection = new(new EphemeralDataProtectionProvider());

    /// <summary>
    /// The audit entries the activation writes.
    /// </summary>
    private readonly ActivationAudit _audit = new();

    /// <summary>
    /// A password validator that runs work of a test while it checks a password.
    /// </summary>
    private readonly HookedPasswordValidator _passwords = new();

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
        services.AddSingleton<ILookupNormalizer, EmailLookupNormalizer>();
        services.AddIdentityCore<User>(static options => options.User.RequireUniqueEmail = true)
            .AddRoles<Role>()
            .AddEntityFrameworkStores<MasterDbContext>();
        services.AddSingleton<IPasswordValidator<User>>(_passwords);
        services.AddSingleton<IDataProtectionProvider>(_protection);
        services.AddScoped<IEmailOutbox>(provider =>
        {
            var outbox = new TwoOrganizations.RecordedEmails(_emails.Sent);
            provider.GetRequiredService<MasterDbContext>().SavedChanges += (_, _) => outbox.Saved();
            return outbox;
        });
        services.AddSingleton<IAuditLogger>(_audit);
        services.AddSingleton<TimeProvider>(_clock);
        services.Configure<EmailOptions>(static options => options.SiteUrl = "https://odc.test");
        services.Configure<ActivationOptions>(static options => options.MinimumRequestDuration = TimeSpan.Zero);
        services.AddSingleton<PasswordLane>();
        services.AddScoped<AccountActivationService>();
        services.AddScoped<IActivationRequests, ActivationRequests>();
        _services = services.BuildServiceProvider();
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _services.DisposeAsync();

    /// <summary>
    /// Review R1-W04-1: the password was saved by Identity outside the lock of the address on the account as the request
    /// read it before the validators, and the requests were closed and the activation audited by two more saves — a
    /// request cut off in between left the account activated with its requests open and nothing in the trail. Now
    /// nothing is written until the validators are done, and then all of it is written by one save.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_activation_cut_off_after_the_password_was_checked_leaves_nothing_half_done()
    {
        var user = await CreateUserAsync("cut.off@example.com");
        var flow = await VerifiedFlowAsync("cut.off@example.com");
        using var cut = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        _passwords.During = async () => await cut.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => InScopeAsync(a => a.CompleteAsync(flow, Password, cut.Token)));
        var stored = await LoadAsync(user.Id);
        Assert.True(stored.AwaitsActivation);
        Assert.False(stored.EmailConfirmed);
        Assert.True(await RequestsOpenAsync());
        Assert.DoesNotContain(_audit.Entries, static e => e.Action == AuditActions.AccountActivated);

        // The step stays open: the owner sets the password again, and the password, the closed requests and the entry
        // of the activation come together.
        var activated = (await InScopeAsync(a => a.CompleteAsync(flow, Password, TestContext.Current.CancellationToken))).Ok();
        Assert.False((await LoadAsync(user.Id)).AwaitsActivation);
        Assert.True((await LoadAsync(user.Id)).EmailConfirmed);
        Assert.False(await RequestsOpenAsync());
        var entry = Assert.Single(_audit.Entries, static e => e.Action == AuditActions.AccountActivated);
        Assert.Equal(activated.Id, entry.UserId);
    }

    /// <summary>
    /// Review R1-W04-1: the password step decides on the account as it is once the password is checked. An address
    /// changed meanwhile (the breached-password check asks a service and takes its time) ends the step: no password, no
    /// proven address, nothing audited — formerly the request's stale account lost its save and the owner was told of a
    /// "concurrency failure" as if their password were wrong.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task An_address_changed_while_the_password_was_checked_sets_no_password()
    {
        var user = await CreateUserAsync("checked@example.com");
        var flow = await VerifiedFlowAsync("checked@example.com");
        _passwords.During = () => MoveAsync(user.Id, "elsewhere@example.com", close: false);

        var result = await InScopeAsync(a => a.CompleteAsync(flow, Password, TestContext.Current.CancellationToken));
        Assert.Equal(AccountActivationService.ExpiredCode, result.Error?.Code);
        var stored = await LoadAsync(user.Id);
        Assert.True(stored.AwaitsActivation);
        Assert.False(stored.EmailConfirmed);
        Assert.Equal("elsewhere@example.com", stored.Email);
        Assert.DoesNotContain(_audit.Entries, static e => e.Action == AuditActions.AccountActivated);
    }

    /// <summary>
    /// Review R1-W04-2: two requests of one browser with the right code (a double submit, a second tab) — the one that
    /// came second found the request verified and answered "expired", and its reservation stayed counted as a wrong code
    /// of the request and of the account. Now it opens the same password step and gives its reservation back.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_right_code_sent_twice_from_one_browser_opens_the_password_step_for_both_and_counts_nothing()
    {
        var user = await CreateUserAsync("twice@example.com");
        var started = (await InScopeAsync(a => a.StartAsync("twice@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(started.Ticket)!));
        var code = CodeIn(Assert.Single(_emails.Sent));

        // The first request goes through the whole check while the second, already counted, compares its code.
        Result<ActivatedAccount>? first = null;
        _protection.RunDuringNextCompare(async () => first = await InScopeAsync(a => a.VerifyAsync(flow, code, TestContext.Current.CancellationToken)));
        var second = await InScopeAsync(a => a.VerifyAsync(flow, code, TestContext.Current.CancellationToken));

        Assert.True(first?.IsSuccess);
        Assert.True(second.IsSuccess, second.Error?.Code);
        Assert.Equal(ActivationStage.Password, (await InScopeAsync(a => a.GetStatusAsync(flow, TestContext.Current.CancellationToken))).Stage);
        await using var scope = _services.CreateAsyncScope();
        var request = Assert.Single(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, request.FailedAttempts);
        Assert.Equal(0, (await LoadAsync(user.Id)).ActivationFailures);
        Assert.DoesNotContain(_audit.Entries, static e => e.Action == AuditActions.ActivationFailed);
        (await InScopeAsync(a => a.CompleteAsync(flow, Password, TestContext.Current.CancellationToken))).Ok();
    }

    /// <summary>
    /// Review R1-W04-3: every check that compared no code was audited as one "during the pause" — of a blocked account
    /// too, which has no pause. The entry names the reason now, while the answer stays that of any wrong code.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_check_that_compares_no_code_is_audited_with_its_reason()
    {
        var user = await CreateUserAsync("reason@example.com");
        var started = (await InScopeAsync(a => a.StartAsync("reason@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(started.Ticket)!));
        var code = CodeIn(Assert.Single(_emails.Sent));
        await ChangeUserAsync(user.Id, static (_, u) =>
        {
            u.SetActive(false);
            return Task.CompletedTask;
        });

        Assert.Equal(AccountActivationService.InvalidCode, (await InScopeAsync(a => a.VerifyAsync(flow, code, TestContext.Current.CancellationToken))).Error?.Code);
        var failed = Assert.Single(_audit.Entries, static e => e.Action == AuditActions.ActivationFailed);
        Assert.Equal("Спроба 1 (код не перевіряється: обліковий запис заблоковано)", failed.Details);
        Assert.Equal(user.Id, failed.UserId);
    }

    [Fact]
    public async Task Owner_proves_the_email_and_chooses_the_first_password()
    {
        var user = await CreateUserAsync("new.user@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        var started = (await activation.StartAsync("  New.User@Example.com ", null, null, TestContext.Current.CancellationToken)).Ok();
        var flow = activation.ReadTicket(started.Ticket)!;
        Assert.Equal(ActivationStage.Code, started.Status.Stage);
        Assert.Equal("new.user@example.com", flow.Email);

        var email = Assert.Single(_emails.Sent);
        Assert.Equal("new.user@example.com", email.To);
        var code = CodeIn(email);
        Assert.DoesNotContain(code, email.Subject, StringComparison.Ordinal);

        var verified = (await activation.VerifyAsync(flow, $"{code[..3]} {code[3..]}", TestContext.Current.CancellationToken)).Ok();
        Assert.False(verified.HasAuthenticator);
        Assert.Equal("new.user@example.com", verified.Email);
        var status = await activation.GetStatusAsync(flow, TestContext.Current.CancellationToken);
        Assert.Equal((ActivationStage.Password, "new.user@example.com"), (status.Stage, status.Email));

        var activated = (await activation.CompleteAsync(flow, Password, TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(user.Id, activated.Id);
        Assert.False(activated.AwaitsActivation);
        Assert.True(activated.EmailConfirmed);

        // The activation is used up: the same browser cannot set a password again. The request stays, closed, until the
        // cleanup (review R1-V02: deleting it would give the address fresh limits at once).
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(flow, "Another-Password-77", TestContext.Current.CancellationToken)).Error?.Code);
        var request = Assert.Single(await scope.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.NotNull(request.CodeEndedAt);
        Assert.True(request.ExpiresAt <= _clock.GetUtcNow());
    }

    [Fact]
    public async Task Addresses_without_an_account_waiting_for_activation_get_the_same_answer_but_no_email()
    {
        var active = await CreateUserAsync("active@example.com");
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        await users.AddPasswordAsync((await users.FindByIdAsync(active.Id.ToString()))!, Password);
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        var unknown = (await activation.StartAsync("nobody@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
        var activated = (await activation.StartAsync("active@example.com", null, null, TestContext.Current.CancellationToken)).Ok();

        Assert.Empty(_emails.Sent);
        Assert.Equal(ActivationStage.Code, unknown.Status.Stage);
        Assert.Equal(unknown.Status.ResendAfterSeconds, activated.Status.ResendAfterSeconds);

        // No code can open the password step of an address without an eligible account.
        var flow = activation.ReadTicket(unknown.Ticket)!;
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, "123456", TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task The_account_is_named_only_to_the_browser_that_entered_the_code()
    {
        // The address of the password step is the account's. A cookie that claims another one shows which of the two is told.
        await CreateUserAsync("named@example.com");
        var ticket = (await InScopeAsync(a => a.StartAsync("named@example.com", null, null, TestContext.Current.CancellationToken))).Ok().Ticket;
        var owner = await InScopeAsync(a => Task.FromResult(a.ReadTicket(ticket)! with { Email = "typed@example.com" }));
        var stranger = owner with { Nonce = "another-browser" };

        // Nothing of the account before the code, in either browser: only what the browser itself carries.
        foreach (var flow in new[] { owner, stranger })
        {
            var before = await InScopeAsync(a => a.GetStatusAsync(flow, TestContext.Current.CancellationToken));
            Assert.Equal((ActivationStage.Code, "typed@example.com"), (before.Stage, before.Email));
        }

        Assert.True((await InScopeAsync(a => a.VerifyAsync(owner, CodeIn(Assert.Single(_emails.Sent)), TestContext.Current.CancellationToken))).IsSuccess);

        var told = await InScopeAsync(a => a.GetStatusAsync(owner, TestContext.Current.CancellationToken));
        Assert.Equal((ActivationStage.Password, "named@example.com"), (told.Stage, told.Email));
        var untold = await InScopeAsync(a => a.GetStatusAsync(stranger, TestContext.Current.CancellationToken));
        Assert.Equal((ActivationStage.Expired, "typed@example.com"), (untold.Stage, untold.Email));
    }

    [Fact]
    public async Task The_password_step_closes_and_names_nobody_once_the_account_moved_to_another_address()
    {
        // The requests are left open here on purpose: the step itself checks that the account still holds the address.
        var user = await CreateUserAsync("before@example.com");
        var ticket = (await InScopeAsync(a => a.StartAsync("before@example.com", null, null, TestContext.Current.CancellationToken))).Ok().Ticket;
        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(ticket)!));
        Assert.True((await InScopeAsync(a => a.VerifyAsync(flow, CodeIn(Assert.Single(_emails.Sent)), TestContext.Current.CancellationToken))).IsSuccess);

        await MoveAsync(user.Id, "after@example.com", close: false);

        var status = await InScopeAsync(a => a.GetStatusAsync(flow, TestContext.Current.CancellationToken));
        Assert.Equal((ActivationStage.Expired, "before@example.com"), (status.Stage, status.Email));
    }

    [Fact]
    public async Task A_code_sent_to_the_former_address_opens_nothing_after_the_address_changed()
    {
        // Review R1-W01: a change of the e-mail left the requests of the former address open, so whoever read that
        // mailbox still chose the password of the account that had moved away from it.
        var user = await CreateUserAsync("former@example.com");
        var started = (await InScopeAsync(a => a.StartAsync("former@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var other = (await InScopeAsync(a => a.StartAsync("former@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var code = CodeIn(Assert.Single(_emails.Sent));
        await MoveAsync(user.Id, "current@example.com", close: true);

        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(started.Ticket)!));
        var otherFlow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(other.Ticket)!));
        Assert.False((await InScopeAsync(a => a.VerifyAsync(flow, code, TestContext.Current.CancellationToken))).IsSuccess);
        Assert.False((await InScopeAsync(a => a.VerifyAsync(otherFlow, code, TestContext.Current.CancellationToken))).IsSuccess);
        Assert.NotEqual(ActivationStage.Password, (await InScopeAsync(a => a.GetStatusAsync(flow, TestContext.Current.CancellationToken))).Stage);
        Assert.Equal(AccountActivationService.ExpiredCode, (await InScopeAsync(a => a.CompleteAsync(flow, Password, TestContext.Current.CancellationToken))).Error?.Code);

        // Closed, not deleted: the former address keeps its limits.
        await using var scope = _services.CreateAsyncScope();
        var requests = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, requests.Count);
        Assert.All(requests, static r => Assert.NotNull(r.CodeEndedAt));
        Assert.True((await LoadAsync(user.Id)).AwaitsActivation);
    }

    [Fact]
    public async Task A_code_that_raced_a_change_of_the_address_opens_nothing_either()
    {
        // Review R1-W01: every step checks that the request's address is still the account's, so a change whose closing
        // of the requests a check raced (the address moved between the check and its answer) opens nothing either.
        var user = await CreateUserAsync("racing@example.com");
        var started = (await InScopeAsync(a => a.StartAsync("racing@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(started.Ticket)!));
        var code = CodeIn(Assert.Single(_emails.Sent));
        await MoveAsync(user.Id, "moved@example.com", close: false);
        Assert.False((await InScopeAsync(a => a.VerifyAsync(flow, code, TestContext.Current.CancellationToken))).IsSuccess);

        // A password step opened before the move sets no password after it.
        var back = await CreateUserAsync("second@example.com");
        var second = (await InScopeAsync(a => a.StartAsync("second@example.com", null, null, TestContext.Current.CancellationToken))).Ok();
        var secondFlow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(second.Ticket)!));
        Assert.True((await InScopeAsync(a => a.VerifyAsync(secondFlow, CodeIn(_emails.Sent[^1]), TestContext.Current.CancellationToken))).IsSuccess);
        await MoveAsync(back.Id, "elsewhere@example.com", close: false);
        Assert.Equal(AccountActivationService.ExpiredCode, (await InScopeAsync(a => a.CompleteAsync(secondFlow, Password, TestContext.Current.CancellationToken))).Error?.Code);
        Assert.True((await LoadAsync(back.Id)).AwaitsActivation);
    }

    [Fact]
    public async Task Too_many_wrong_codes_end_the_code_even_for_the_right_one()
    {
        await CreateUserAsync("guess@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var flow = activation.ReadTicket((await activation.StartAsync("guess@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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

        var first = (await activation.StartAsync("resend@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
        _clock.Advance(TimeSpan.FromSeconds(20));

        // During the pause the same browser keeps its request (and its nonce) and no second e-mail goes out.
        var again = (await activation.StartAsync("resend@example.com", activation.ReadTicket(first.Ticket), null, TestContext.Current.CancellationToken)).Ok();
        Assert.Single(_emails.Sent);
        Assert.Equal(activation.ReadTicket(first.Ticket), activation.ReadTicket(again.Ticket));
        Assert.InRange(again.Status.ResendAfterSeconds, 39, 40);

        _clock.Advance(TimeSpan.FromSeconds(41));
        var second = (await activation.StartAsync("resend@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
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
            Assert.True((await activation.StartAsync("flood@example.com", null, null, TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        // While the last code can still be entered, another browser gets a request that code opens, but no new code.
        var other = (await activation.StartAsync("flood@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(55 * 60, other.Status.ResendAfterSeconds);
        Assert.Equal(6, await CountChallengesAsync());

        _clock.Advance(TimeSpan.FromMinutes(10));
        Assert.Equal("too_many_codes", (await activation.StartAsync("flood@example.com", null, null, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task Only_the_browser_that_entered_the_code_chooses_the_password()
    {
        await CreateUserAsync("owner@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();

        // A ticket of the owner's request in another browser (a copied cookie): the same request, another nonce.
        var owner = activation.ReadTicket((await activation.StartAsync("owner@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
            var flow = activation.ReadTicket((await activation.StartAsync("patient@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
            var wrong = CodeIn(_emails.Sent[^1]) == "000000" ? "111111" : "000000";
            for (var attempt = 0; attempt < perCode; attempt++)
            {
                Assert.False((await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).IsSuccess);
            }

            _clock.Advance(TimeSpan.FromMinutes(2));
        }

        // During the pause the account answers like an unknown address: no codes, nothing a code could open.
        var sent = _emails.Sent.Count;
        var locked = activation.ReadTicket((await activation.StartAsync("patient@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
        await later.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("patient@example.com", null, null, TestContext.Current.CancellationToken);
        Assert.Equal(sent + 1, _emails.Sent.Count);
    }

    [Fact]
    public async Task Two_requests_for_a_code_at_the_same_moment_send_one_code()
    {
        await CreateUserAsync("twice@example.com");

        var starts = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var scope = _services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<AccountActivationService>().StartAsync("twice@example.com", null, null, TestContext.Current.CancellationToken)).IsSuccess;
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
        var owner = (await activation.StartAsync("mine@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";
        _clock.Advance(TimeSpan.FromSeconds(10));

        var stranger = (await activation.StartAsync("mine@example.com", null, null, TestContext.Current.CancellationToken)).Ok();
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
        var asksAgain = (await activation.StartAsync("mine@example.com", strangerFlow, null, TestContext.Current.CancellationToken)).Ok();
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
        var first = activation.ReadTicket((await activation.StartAsync("second@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        _clock.Advance(TimeSpan.FromSeconds(5));
        var owner = activation.ReadTicket((await activation.StartAsync("second@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));

        // The owner types the code from the e-mail into the browser that asked second: it opens the password step there.
        var verified = await activation.VerifyAsync(owner, $"{code[..3]}-{code[3..]}", TestContext.Current.CancellationToken);
        Assert.True(verified.IsSuccess);
        Assert.Equal(ActivationStage.Password, (await activation.GetStatusAsync(owner, TestContext.Current.CancellationToken)).Stage);

        // The code is spent: the browser that asked first can no longer use it — answered like any wrong code, so a
        // stranger holding that request learns nothing of the owner (review R1-V02).
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(first, code, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.ExpiredCode, (await activation.CompleteAsync(first, Password, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.True((await activation.CompleteAsync(owner, Password, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task A_request_of_another_browser_follows_the_newest_code()
    {
        await CreateUserAsync("follows@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        await activation.StartAsync("follows@example.com", null, null, TestContext.Current.CancellationToken);
        var other = activation.ReadTicket((await activation.StartAsync("follows@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var oldCode = CodeIn(Assert.Single(_emails.Sent));

        // A newer code (asked for from a third browser) replaces the old one there too.
        _clock.Advance(TimeSpan.FromMinutes(2));
        var third = activation.ReadTicket((await activation.StartAsync("follows@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var newCode = CodeIn(_emails.Sent[^1]);
        if (oldCode != newCode)
        {
            Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(other, oldCode, TestContext.Current.CancellationToken)).Error?.Code);
        }

        Assert.True((await activation.VerifyAsync(other, newCode, TestContext.Current.CancellationToken)).IsSuccess);
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(third, newCode, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task A_request_of_another_browser_opens_nothing_once_the_code_expired()
    {
        await CreateUserAsync("late@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        await activation.StartAsync("late@example.com", null, null, TestContext.Current.CancellationToken);
        var other = activation.ReadTicket((await activation.StartAsync("late@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
            await activation.StartAsync("crowded@example.com", null, null, TestContext.Current.CancellationToken);
            for (var i = 0; i < 4; i++)
            {
                flows.Add(activation.ReadTicket((await activation.StartAsync("crowded@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!);
            }

            code = CodeIn(Assert.Single(_emails.Sent));
        }

        var wrong = code == "000000" ? "111111" : "000000";
        using var gate = new Barrier(flows.Count);
        var guesses = flows.Select(flow => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            Assert.True(gate.SignalAndWait(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "Not every request came to the start: one failed before it.");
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
        Assert.True((await activation.StartAsync("crowd@example.com", null, null, TestContext.Current.CancellationToken)).IsSuccess);
        for (var i = 0; i < limits.MaxOtherBrowsersPerHour; i++)
        {
            Assert.True((await activation.StartAsync("crowd@example.com", null, null, TestContext.Current.CancellationToken)).IsSuccess);
        }

        Assert.Equal("too_many_codes", (await activation.StartAsync("crowd@example.com", null, null, TestContext.Current.CancellationToken)).Error?.Code);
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
                var flow = activation.ReadTicket((await activation.StartAsync(address, null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
                var flow = activation.ReadTicket((await activation.StartAsync(address, null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
            var flow = activation.ReadTicket((await activation.StartAsync("ceiling@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
            var flow = activation.ReadTicket((await activation.StartAsync("ceiling@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
        var ownerFlow = ownerActivation.ReadTicket((await ownerActivation.StartAsync("ceiling@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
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
        var flow = activation.ReadTicket((await activation.StartAsync("edge@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";

        // The last wrong code before the ceiling: from now on a six-digit code matches nothing, not even the right one.
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(AccountActivationService.InvalidCode, (await activation.VerifyAsync(flow, code, TestContext.Current.CancellationToken)).Error?.Code);

        _clock.Advance(TimeSpan.FromMinutes(2));
        var next = activation.ReadTicket((await activation.StartAsync("edge@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        Assert.Equal(2, _emails.Sent.Count);
        Assert.True((await activation.VerifyAsync(next, LongCode().Match(_emails.Sent[^1].Text).Value, TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task Every_spelling_that_finds_the_account_shares_its_limits()
    {
        // Review R1-T03: the long s (U+017F) stayed itself in lower case but found the account of "s" in Identity, which
        // compares upper case; hashed in lower case it was another address with limits of its own. Since review R4-Y01
        // the address check refuses every mailbox that is not ASCII (like a decomposed accent before it), so such a
        // spelling gets no request at all, and the spellings left differ only in case.
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        Assert.False((await activation.StartAsync("\u017Fam@example.com", null, null, TestContext.Current.CancellationToken)).IsSuccess);
        Assert.Empty(_emails.Sent);
        for (var i = 0; i < 5; i++)
        {
            var spelling = i % 2 == 0 ? "sam@example.com" : "Sam@example.com";
            Assert.True((await activation.StartAsync(spelling, null, null, TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        // While the last code is open another browser gets a request of its own that follows it (review R1-Q04); once it
        // expired, the hour's limit of every spelling together answers.
        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal("too_many_codes", (await activation.StartAsync("SAM@EXAMPLE.COM", null, null, TestContext.Current.CancellationToken)).Error?.Code);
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
            flow = activation.ReadTicket((await activation.StartAsync("parallel@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        }

        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";
        using var gate = new Barrier(12);
        var guesses = Enumerable.Range(0, 12).Select(_ => Task.Run(async () =>
        {
            await using var scope = _services.CreateAsyncScope();
            var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
            Assert.True(gate.SignalAndWait(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken), "Not every request came to the start: one failed before it.");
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
    public async Task Codes_guessed_at_once_by_many_browsers_compare_no_more_codes_than_the_account_allows()
    {
        // Review R1-V01: a code was compared before its failure was counted, and a guess whose save lost a race was not
        // counted at all, so parallel guesses passed the pause and the ceiling. Now every check is reserved first: sixteen
        // requests of the address (the code's and fifteen of other browsers) guessed five times each, all at once, compare
        // exactly the codes the account allows before its pause, and every one of the eighty checks is counted.
        var user = await CreateUserAsync("race@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        var flows = new List<ActivationFlow>();
        await using (var start = _services.CreateAsyncScope())
        {
            var activation = start.ServiceProvider.GetRequiredService<AccountActivationService>();
            for (var i = 0; i < 16; i++)
            {
                flows.Add(activation.ReadTicket((await activation.StartAsync("race@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!);
            }
        }

        var code = CodeIn(Assert.Single(_emails.Sent));
        var wrong = code == "000000" ? "111111" : "000000";
        _protection.Reset();
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var guesses = flows.SelectMany(flow => Enumerable.Range(0, limits.MaxFailedAttempts).Select(_ => GuessAsync(flow))).ToList();
        go.SetResult();
        var answers = await Task.WhenAll(guesses);

        Assert.Equal(limits.MaxFailedAttemptsPerAccount, _protection.Compared);
        Assert.Equal(flows.Count * (limits.MaxFailedAttempts - 1), answers.Count(static a => a == AccountActivationService.InvalidCode));
        Assert.Equal(flows.Count, answers.Count(static a => a == AccountActivationService.ExpiredCode));
        await using var check = _services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<MasterDbContext>();
        var stored = await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken);
        Assert.Equal(limits.MaxFailedAttemptsPerAccount, stored.ActivationFailures);
        Assert.NotNull(stored.ActivationPausedUntil);
        Assert.Equal(flows.Count * limits.MaxFailedAttempts, await db.ActivationChallenges.SumAsync(static c => c.FailedAttempts, TestContext.Current.CancellationToken));

        async Task<string?> GuessAsync(ActivationFlow flow)
        {
            await go.Task;
            await using var scope = _services.CreateAsyncScope();
            return (await scope.ServiceProvider.GetRequiredService<AccountActivationService>().VerifyAsync(flow, wrong, TestContext.Current.CancellationToken)).Error?.Code;
        }
    }

    [Fact]
    public async Task A_right_code_takes_its_reserved_check_back()
    {
        // Review R1-V01: the check is counted before the code is compared; the right code must not count as a failure.
        var user = await CreateUserAsync("right@example.com");
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var flow = activation.ReadTicket((await activation.StartAsync("right@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
        var code = CodeIn(Assert.Single(_emails.Sent));
        Assert.False((await activation.VerifyAsync(flow, code == "000000" ? "111111" : "000000", TestContext.Current.CancellationToken)).IsSuccess);

        Assert.True((await activation.VerifyAsync(flow, code, TestContext.Current.CancellationToken)).IsSuccess);

        await using var check = _services.CreateAsyncScope();
        var db = check.ServiceProvider.GetRequiredService<MasterDbContext>();
        Assert.Equal(1, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id, TestContext.Current.CancellationToken)).ActivationFailures);
        Assert.Equal(1, (await db.ActivationChallenges.AsNoTracking().SingleAsync(c => c.Id == flow.ChallengeId, TestContext.Current.CancellationToken)).FailedAttempts);
    }

    [Fact]
    public async Task A_stranger_learns_nothing_of_the_account_behind_an_address()
    {
        // Review R1-V02: every path of the activation (asking for a code, entering one, the state after a reload, setting
        // the password) answers a stranger alike for an address without an account, one waiting for activation, one
        // with a password, a paused one, one sent only long codes, a blocked one and one its owner activates meanwhile
        // (its code entered elsewhere answered "expired" and the activation deleted the address's requests, starting its
        // limits afresh).
        var past = _clock.GetUtcNow().AddDays(-2);
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        var expected = await ObserveAsync("nobody.here@example.com");

        await CreateUserAsync("waiting.one@example.com");
        Assert.Equal(expected, await ObserveAsync("waiting.one@example.com"));

        var withPassword = await CreateUserAsync("has.password@example.com");
        await ChangeUserAsync(withPassword.Id, async (users, user) => Assert.True((await users.AddPasswordAsync(user, Password)).Succeeded));
        Assert.Equal(expected, await ObserveAsync("has.password@example.com"));

        var paused = await CreateUserAsync("paused.one@example.com");
        await ChangeUserAsync(paused.Id, (users, user) =>
        {
            for (var i = 0; i < limits.MaxFailedAttemptsPerAccount; i++)
            {
                user.RecordActivationFailure(_clock.GetUtcNow(), limits.MaxFailedAttemptsPerAccount, limits.MaxFailedAttemptsInTotal, limits.FirstAccountPause, limits.LongestAccountPause);
            }

            return Task.CompletedTask;
        });
        Assert.Equal(expected, await ObserveAsync("paused.one@example.com"));

        var longCodes = await CreateUserAsync("long.codes@example.com");
        await ChangeUserAsync(longCodes.Id, (users, user) =>
        {
            for (var i = 0; i < limits.MaxFailedAttemptsInTotal; i++)
            {
                user.RecordActivationFailure(past, limits.MaxFailedAttemptsPerAccount, limits.MaxFailedAttemptsInTotal, limits.FirstAccountPause, limits.LongestAccountPause);
            }

            return Task.CompletedTask;
        });
        Assert.Equal(expected, await ObserveAsync("long.codes@example.com"));

        var blocked = await CreateUserAsync("blocked.one@example.com");
        await ChangeUserAsync(blocked.Id, (users, user) =>
        {
            user.SetActive(false);
            return Task.CompletedTask;
        });
        Assert.Equal(expected, await ObserveAsync("blocked.one@example.com"));

        // The owner enters the e-mailed code and sets the password right after asking; the stranger who asks next sees
        // the same as for every other address.
        await CreateUserAsync("activates.now@example.com");
        Assert.Equal(expected, await ObserveAsync("activates.now@example.com", async (activation, flow) =>
        {
            Assert.True((await activation.VerifyAsync(flow, CodeIn(_emails.Sent[^1]), TestContext.Current.CancellationToken)).IsSuccess);
            Assert.True((await activation.CompleteAsync(flow, Password, TestContext.Current.CancellationToken)).IsSuccess);
        }));
    }

    [Fact]
    public async Task Activating_an_account_does_not_give_its_address_fresh_limits()
    {
        // Review R1-V02: the activation deleted every request of the address, so the hour's codes started afresh at once
        // — unlike for any other address — and told a stranger the account had just been activated.
        await CreateUserAsync("fresh@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        ActivationFlow? last = null;
        for (var i = 0; i < limits.MaxCodesPerHour; i++)
        {
            last = activation.ReadTicket((await activation.StartAsync("fresh@example.com", null, null, TestContext.Current.CancellationToken)).Ok().Ticket)!;
            _clock.Advance(limits.ResendInterval + TimeSpan.FromSeconds(1));
        }

        Assert.True((await activation.VerifyAsync(last!, CodeIn(_emails.Sent[^1]), TestContext.Current.CancellationToken)).IsSuccess);
        Assert.True((await activation.CompleteAsync(last!, Password, TestContext.Current.CancellationToken)).IsSuccess);

        _clock.Advance(limits.CodeLifetime);
        Assert.Equal(limits.MaxCodesPerHour, await CountChallengesAsync());
        Assert.Equal("too_many_codes", (await activation.StartAsync("fresh@example.com", null, null, TestContext.Current.CancellationToken)).Error?.Code);
    }

    [Fact]
    public async Task A_stranger_who_used_up_the_codes_of_their_network_keeps_nobody_else_from_a_code()
    {
        // Review R1-N01: the codes of an hour were budgeted per address only, so anyone who knew it could use them up and
        // keep the owner from activating. Now each network (an IPv4 address, an IPv6 /64) has a budget of its own.
        await CreateUserAsync("budget@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        for (var i = 0; i < limits.MaxCodesPerHour; i++)
        {
            // Two addresses of one IPv6 /48 are one network: one subscriber may have all of it (audit RATE-09).
            var source = i % 2 == 0 ? "2001:db8:1:2::10" : "2001:db8:1:77::99";
            Assert.True((await activation.StartAsync("budget@example.com", null, source, TestContext.Current.CancellationToken)).IsSuccess);
            _clock.Advance(limits.ResendInterval + TimeSpan.FromSeconds(1));
        }

        Assert.Equal(limits.MaxCodesPerHour, _emails.Sent.Count);
        _clock.Advance(limits.CodeLifetime);
        Assert.Equal("too_many_codes", (await activation.StartAsync("budget@example.com", null, "2001:db8:1:3::abc", TestContext.Current.CancellationToken)).Error?.Code);

        // The owner, on another network, gets the next code at once, and it opens the password step.
        var owner = (await activation.StartAsync("budget@example.com", null, "198.51.100.20", TestContext.Current.CancellationToken)).Ok();
        Assert.Equal(limits.MaxCodesPerHour + 1, _emails.Sent.Count);
        Assert.True((await activation.VerifyAsync(activation.ReadTicket(owner.Ticket)!, CodeIn(_emails.Sent[^1]), TestContext.Current.CancellationToken)).IsSuccess);
    }

    [Fact]
    public async Task The_address_has_a_ceiling_of_codes_that_no_single_network_reaches()
    {
        // Review R1-N01: the mailbox still gets a bounded number of codes an hour, whatever the networks asking.
        await CreateUserAsync("ceiling.of.codes@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        Assert.True(limits.MaxCodesPerAddressPerHour > limits.MaxCodesPerHour);
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        var sent = 0;
        for (var network = 0; sent < limits.MaxCodesPerAddressPerHour; network++)
        {
            for (var i = 0; i < limits.MaxCodesPerHour && sent < limits.MaxCodesPerAddressPerHour; i++, sent++)
            {
                Assert.True((await activation.StartAsync("ceiling.of.codes@example.com", null, $"203.0.113.{network}", TestContext.Current.CancellationToken)).IsSuccess);
                _clock.Advance(limits.ResendInterval + TimeSpan.FromSeconds(1));
            }
        }

        Assert.Equal(limits.MaxCodesPerAddressPerHour, _emails.Sent.Count);
        _clock.Advance(limits.CodeLifetime);
        Assert.Equal("too_many_codes", (await activation.StartAsync("ceiling.of.codes@example.com", null, "198.51.100.77", TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(limits.MaxCodesPerAddressPerHour, _emails.Sent.Count);
    }

    [Fact]
    public async Task Another_network_still_follows_the_code_after_one_network_used_up_its_requests()
    {
        // Review R1-N01: the requests of other browsers had one budget per address; a stranger who used it up kept the
        // owner's second browser from a request the e-mailed code opens.
        await CreateUserAsync("follow.budget@example.com");
        var limits = _services.GetRequiredService<Microsoft.Extensions.Options.IOptions<ActivationOptions>>().Value;
        await using var scope = _services.CreateAsyncScope();
        var activation = scope.ServiceProvider.GetRequiredService<AccountActivationService>();
        Assert.True((await activation.StartAsync("follow.budget@example.com", null, "198.51.100.20", TestContext.Current.CancellationToken)).IsSuccess);
        for (var i = 0; i < limits.MaxOtherBrowsersPerHour; i++)
        {
            Assert.True((await activation.StartAsync("follow.budget@example.com", null, "203.0.113.5", TestContext.Current.CancellationToken)).IsSuccess);
        }

        Assert.Equal("too_many_codes", (await activation.StartAsync("follow.budget@example.com", null, "203.0.113.5", TestContext.Current.CancellationToken)).Error?.Code);
        var owner = (await activation.StartAsync("follow.budget@example.com", null, "198.51.100.21", TestContext.Current.CancellationToken)).Ok();
        Assert.True((await activation.VerifyAsync(activation.ReadTicket(owner.Ticket)!, CodeIn(Assert.Single(_emails.Sent)), TestContext.Current.CancellationToken)).IsSuccess);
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

        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        using var maintenance = new MaintenanceState(scopes, _clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<MaintenanceState>.Instance);
        var pause = new MaintenancePause(maintenance, Microsoft.Extensions.Options.Options.Create(new MaintenanceOptions()), _clock);
        using var cleanup = new ActivationCleanupService(scopes, pause, _clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<ActivationCleanupService>.Instance);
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
    /// Moves an account to another address in a scope of its own, as the profile and the user card do.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="email">The new address.</param>
    /// <param name="close">Whether the activation requests are closed with the change (else a check raced it).</param>
    /// <returns>A task.</returns>
    private async Task MoveAsync(Guid id, string email, bool close)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = (await users.FindByIdAsync(id.ToString()))!;
        var previous = user.Email;
        user.Email = email;
        user.UserName = email;
        await using var transaction = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        if (close)
        {
            await scope.ServiceProvider.GetRequiredService<IActivationRequests>().CloseForChangedEmailAsync(user, previous, TestContext.Current.CancellationToken);
        }

        Assert.True((await users.UpdateAsync(user)).Succeeded);
        await transaction.CommitAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Reads an account in a scope of its own.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <returns>The account as the database holds it.</returns>
    private async Task<User> LoadAsync(Guid id)
    {
        await using var scope = _services.CreateAsyncScope();
        return (await scope.ServiceProvider.GetRequiredService<UserManager<User>>().FindByIdAsync(id.ToString()))!;
    }

    /// <summary>
    /// Changes an account in a scope of its own and saves it.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeUserAsync(Guid id, Func<UserManager<User>, User, Task> change)
    {
        await using var scope = _services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = (await users.FindByIdAsync(id.ToString()))!;
        await change(users, user);
        await scope.ServiceProvider.GetRequiredService<MasterDbContext>().SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Goes through every path of the activation for an address as a stranger sees it (review R1-V02): a code is asked
    /// for, another browser asks within the pause, enters wrong codes, reads the state, tries to set a password, and a
    /// third browser asks after the pause and enters a wrong code. The clock moves on two hours afterwards, so the next
    /// address starts alike.
    /// </summary>
    /// <param name="address">The address.</param>
    /// <param name="owner">What the owner does with the first browser's request right after asking, if anything.</param>
    /// <returns>What the stranger saw, in order.</returns>
    private async Task<List<string>> ObserveAsync(string address, Func<AccountActivationService, ActivationFlow, Task>? owner = null)
    {
        var seen = new List<string>();
        var sent = _emails.Sent.Count;
        var first = (await InScopeAsync(a => a.StartAsync(address, null, null, TestContext.Current.CancellationToken))).Ok();
        seen.Add($"start: {first.Status.Stage} {first.Status.ResendAfterSeconds}");
        var wrong = _emails.Sent.Count > sent && CodeIn(_emails.Sent[^1]) == "000000" ? "111111" : "000000";
        if (owner is not null)
        {
            await InScopeAsync(async a =>
            {
                await owner(a, a.ReadTicket(first.Ticket)!);
                return true;
            });
        }

        _clock.Advance(TimeSpan.FromSeconds(10));
        var other = (await InScopeAsync(a => a.StartAsync(address, null, null, TestContext.Current.CancellationToken))).Ok();
        var otherFlow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(other.Ticket)!));
        seen.Add($"other browser: {other.Status.Stage} {other.Status.ResendAfterSeconds} {(otherFlow.ChallengeId == (await InScopeAsync(a => Task.FromResult(a.ReadTicket(first.Ticket)!))).ChallengeId ? "same request" : "own request")}");
        for (var i = 0; i < 2; i++)
        {
            seen.Add("code: " + Describe(await InScopeAsync(a => a.VerifyAsync(otherFlow, wrong, TestContext.Current.CancellationToken))));
        }

        var status = await InScopeAsync(a => a.GetStatusAsync(otherFlow, TestContext.Current.CancellationToken));
        seen.Add($"status: {status.Stage} {status.ResendAfterSeconds}");
        seen.Add("password: " + Describe(await InScopeAsync(a => a.CompleteAsync(otherFlow, Password, TestContext.Current.CancellationToken))));

        _clock.Advance(TimeSpan.FromMinutes(2));
        var third = (await InScopeAsync(a => a.StartAsync(address, null, null, TestContext.Current.CancellationToken))).Ok();
        var thirdFlow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(third.Ticket)!));
        seen.Add($"later: {third.Status.Stage} {third.Status.ResendAfterSeconds}");
        seen.Add("code: " + Describe(await InScopeAsync(a => a.VerifyAsync(thirdFlow, wrong, TestContext.Current.CancellationToken))));
        var again = (await InScopeAsync(a => a.StartAsync(address, thirdFlow, null, TestContext.Current.CancellationToken))).Ok();
        seen.Add($"asks again: {again.Status.Stage} {again.Status.ResendAfterSeconds} {(await InScopeAsync(a => Task.FromResult(a.ReadTicket(again.Ticket)!.ChallengeId)) == thirdFlow.ChallengeId ? "same request" : "new request")}");
        _clock.Advance(TimeSpan.FromHours(2));
        return seen;

        static string Describe<T>(Result<T> result) => result.IsSuccess ? "success" : $"{result.Error.Code}: {result.Error.Message}";
    }

    /// <summary>
    /// Runs work with the activation service of a scope of its own (a request of its own).
    /// </summary>
    /// <typeparam name="T">The type of the result.</typeparam>
    /// <param name="work">The work.</param>
    /// <returns>The result.</returns>
    private async Task<T> InScopeAsync<T>(Func<AccountActivationService, Task<T>> work)
    {
        await using var scope = _services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<AccountActivationService>());
    }

    /// <summary>
    /// Asks a code for an address and enters it in the same browser, which opens the password step.
    /// </summary>
    /// <param name="address">The address of an account awaiting activation.</param>
    /// <returns>The browser's activation.</returns>
    private async Task<ActivationFlow> VerifiedFlowAsync(string address)
    {
        var started = (await InScopeAsync(a => a.StartAsync(address, null, null, TestContext.Current.CancellationToken))).Ok();
        var flow = await InScopeAsync(a => Task.FromResult(a.ReadTicket(started.Ticket)!));
        Assert.True((await InScopeAsync(a => a.VerifyAsync(flow, CodeIn(_emails.Sent[^1]), TestContext.Current.CancellationToken))).IsSuccess);
        return flow;
    }

    /// <summary>
    /// Determines whether every activation request is still open (none was closed by an activation).
    /// </summary>
    /// <returns><see langword="true"/> when every request is open.</returns>
    private async Task<bool> RequestsOpenAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var now = _clock.GetUtcNow();
        var requests = await scope.ServiceProvider.GetRequiredService<MasterDbContext>().ActivationChallenges.AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        Assert.NotEmpty(requests);
        return requests.All(r => r.ExpiresAt > now);
    }

    /// <summary>
    /// Data Protection that counts how often a stored activation code is decrypted: every comparison of a typed code
    /// decrypts it once.
    /// </summary>
    /// <param name="inner">The real provider.</param>
    private sealed class CountingProtection(IDataProtectionProvider inner) : IDataProtectionProvider
    {
        /// <summary>
        /// The decryptions of codes counted since the last <see cref="Reset"/>.
        /// </summary>
        private int _compared;

        /// <summary>
        /// Work run once, during the next decryption of a code.
        /// </summary>
        private Func<Task>? _duringCompare;

        /// <summary>
        /// Gets the decryptions of codes counted since the last <see cref="Reset"/>.
        /// </summary>
        public int Compared => Volatile.Read(ref _compared);

        /// <inheritdoc />
        public IDataProtector CreateProtector(string purpose)
            => purpose == "ODC.Identity.ActivationCode.v1" ? new Counter(inner.CreateProtector(purpose), this) : inner.CreateProtector(purpose);

        /// <summary>
        /// Starts counting afresh.
        /// </summary>
        public void Reset() => Interlocked.Exchange(ref _compared, 0);

        /// <summary>
        /// Runs work once, during the next decryption of a code: after the check was reserved and before the code is
        /// compared, so another request can run meanwhile.
        /// </summary>
        /// <param name="work">The work.</param>
        public void RunDuringNextCompare(Func<Task> work) => Volatile.Write(ref _duringCompare, work);

        /// <summary>
        /// Counts one decryption.
        /// </summary>
        private void Count()
        {
            Interlocked.Increment(ref _compared);
            if (Interlocked.Exchange(ref _duringCompare, null) is { } work)
            {
                // The protector is synchronous: the work runs on the thread pool and is waited for.
                Task.Run(work).GetAwaiter().GetResult();
            }
        }

        /// <summary>
        /// A protector of codes that counts its decryptions.
        /// </summary>
        /// <param name="protector">The real protector.</param>
        /// <param name="owner">Where the decryptions are counted.</param>
        private sealed class Counter(IDataProtector protector, CountingProtection owner) : IDataProtector
        {
            /// <inheritdoc />
            public IDataProtector CreateProtector(string purpose) => protector.CreateProtector(purpose);

            /// <inheritdoc />
            public byte[] Protect(byte[] plaintext) => protector.Protect(plaintext);

            /// <inheritdoc />
            public byte[] Unprotect(byte[] protectedData)
            {
                owner.Count();
                return protector.Unprotect(protectedData);
            }
        }
    }

    /// <summary>
    /// A password validator that accepts every password and runs work of a test, once, while it checks one.
    /// </summary>
    private sealed class HookedPasswordValidator : IPasswordValidator<User>
    {
        /// <summary>
        /// Gets or sets work run during the next check.
        /// </summary>
        public Func<Task>? During { get; set; }

        /// <inheritdoc />
        public async Task<IdentityResult> ValidateAsync(UserManager<User> manager, User user, string? password)
        {
            var work = During;
            During = null;
            if (work is not null)
            {
                await work();
            }

            return IdentityResult.Success;
        }
    }

    /// <summary>
    /// An audit logger that keeps the entries of the activation (action, account and details), written at once or with
    /// the next save.
    /// </summary>
    private sealed class ActivationAudit : IAuditLogger
    {
        /// <summary>
        /// The entries.
        /// </summary>
        private readonly ConcurrentQueue<(string Action, Guid? UserId, string? Details)> _entries = new();

        /// <summary>
        /// Gets the entries in order.
        /// </summary>
        public IReadOnlyList<(string Action, Guid? UserId, string? Details)> Entries => [.. _entries];

        /// <inheritdoc />
        public void Add(string action, string? entityType = null, string? entityId = null, string? details = null, AuditTrail trail = AuditTrail.Either)
            => _entries.Enqueue((action, null, details));

        /// <inheritdoc />
        public void AddFor(string action, Guid userId, string? userName, string? details = null) => _entries.Enqueue((action, userId, details));

        /// <inheritdoc />
        public void Discard()
        {
            // An attempt of these tests is cut off before it adds its entry: there is nothing to take back.
        }

        /// <inheritdoc />
        public Task WriteAsync(string action, Guid? userId, string? userName, string? details, CancellationToken cancellationToken)
        {
            _entries.Enqueue((action, userId, details));
            return Task.CompletedTask;
        }
    }
}
