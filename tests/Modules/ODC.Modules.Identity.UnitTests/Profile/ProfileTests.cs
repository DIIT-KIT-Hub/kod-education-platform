using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Auth.Services;
using ODC.Modules.Identity.Profile.Commands.ConfirmEmail;
using ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;
using ODC.Modules.Identity.Profile.Commands.RemovePasskey;
using ODC.Modules.Identity.Profile.Commands.ReplaceAuthenticator;
using ODC.Modules.Identity.Profile.Commands.SendEmailConfirmation;
using ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;
using ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;
using ODC.Modules.Identity.Profile.Commands.StartReplacingAuthenticator;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;
using ODC.Modules.Identity.Profile.Options;
using ODC.Modules.Identity.Profile.Queries.GetProfile;
using ODC.Modules.Identity.Profile.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Guards;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Security;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.UnitTests.Profile;

/// <summary>
/// The user's own profile: what it shows, what the user may change (names and e-mail only with the right to manage
/// their own account), the photo, new recovery codes and signing out elsewhere.
/// </summary>
public sealed class ProfileTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases of the class.
    /// </summary>
    private readonly PostgresDatabase _database;

    /// <summary>
    /// The identity service the tests script.
    /// </summary>
    private readonly ScriptedIdentity _identity;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// The Data Protection keys every container of a test shares (a token issued by one is read by the next).
    /// </summary>
    private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();

    /// <summary>
    /// The clock of the confirmations and the lockout.
    /// </summary>
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.UtcNow);

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public ProfileTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _identity = new ScriptedIdentity(_world.Master);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_profile_shows_the_positions_main_first_the_modules_and_the_permissions()
    {
        var profile = (await As(_world.HrA).SendAsync(new GetProfileQuery())).Ok();

        Assert.Equal(_world.HrA.Email, profile.Email);
        Assert.Equal(2, profile.Positions.Count);
        Assert.True(profile.Positions[0].IsPrimary);
        Assert.Equal(_world.AHr.Id, profile.Positions[0].UnitId);
        Assert.Contains(AppModule.Users, profile.Modules);
        Assert.Contains(profile.Permissions, p => p.Code == Permissions.Users.Manage);
        Assert.DoesNotContain(profile.Permissions, p => p.Code == Permissions.Roles.Manage);
        Assert.Equal(7, profile.RecoveryCodesLeft);
    }

    [Fact]
    public async Task Only_an_administrator_whose_scope_covers_all_positions_edits_their_own_names()
    {
        Assert.False((await As(_world.EmployeeA).SendAsync(new GetProfileQuery())).Ok().CanEditPersonalData);

        // The HR specialist of A also works in B, where users.manage does not apply.
        Assert.False((await As(_world.HrA).SendAsync(new GetProfileQuery())).Ok().CanEditPersonalData);
        Assert.True((await As(_world.Admin).SendAsync(new GetProfileQuery())).Ok().CanEditPersonalData);
    }

    [Fact]
    public async Task Everyone_changes_their_phone()
    {
        var result = await As(_world.EmployeeA).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, null, "+380501112233")));

        Assert.True(result.IsSuccess);
        Assert.Equal("+380501112233", Fresh(_world.EmployeeA).PhoneNumber);

        // Saved like any change of the account, so it holds only while the sign-in of the request stands (review R1-A02).
        Assert.Equal([$"Update {_world.EmployeeA.Email}"], _identity.Calls);
    }

    [Fact]
    public async Task A_phone_saved_over_a_parallel_change_keeps_what_that_change_wrote()
    {
        _identity.BeforeSave = attempt => attempt == 1
            ? ChangeElsewhereAsync(_world.EmployeeA.Id, static other => other.UpdatePersonalData("Паралельна", other.FirstName, other.MiddleName, other.PhoneNumber))
            : Task.CompletedTask;

        var result = await As(_world.EmployeeA).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, null, "+380501112233")));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = Fresh(_world.EmployeeA);
        Assert.Equal(("Паралельна", "+380501112233"), (stored.LastName, stored.PhoneNumber));
    }

    [Fact]
    public async Task An_employee_cannot_change_their_names_or_e_mail()
    {
        var employee = As(_world.EmployeeA);

        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto("Нове", null, null, null, null)))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "new@example.com", null)))).Failure());
    }

    [Fact]
    public async Task Sending_the_same_names_changes_nothing_but_the_phone()
    {
        var current = Reload(_world.EmployeeA);
        var result = await As(_world.EmployeeA).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(current.LastName, current.FirstName, current.MiddleName, current.Email!.ToUpperInvariant(), null)));

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task The_notice_to_the_former_address_is_written_by_the_save_that_changes_the_e_mail()
    {
        // Review R4-Q03: the notice was sent after the change was committed, in a save of its own with the request's token,
        // so a process that died or a request that was cancelled in between changed the address without telling the
        // former one.
        Reload(_world.Admin).EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var previous = _world.Admin.Email!;

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "moved@example.com", null, _identity.ValidCode)));

        Assert.True(result.IsSuccess);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.Email)) && save.Notices == 1);
        Assert.Equal(previous, Assert.Single(outbox.Stored()).To);
    }

    [Fact]
    public async Task A_new_address_is_unproven_and_an_unproven_former_one_is_told_without_names()
    {
        // Review R1-X01: the profile left a changed address confirmed, and the notice named the person and the new address
        // to a former address nobody had proved. Review R1-Y02: such an address was then told nothing at all; it gets a
        // notice that names neither.
        Reload(_world.Admin).EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);

        Assert.True((await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "first.move@example.com", null, _identity.ValidCode)))).IsSuccess);
        Assert.False(Reload(_world.Admin).EmailConfirmed);
        Assert.False((await As(_world.Admin).SendAsync(new GetProfileQuery())).Ok().EmailConfirmed);
        Assert.Single(outbox.Stored());

        // The unproven address moves again: it is told, without the person or the new address.
        Assert.True((await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "second.move@example.com", null, _identity.ValidCode)))).IsSuccess);
        var notices = outbox.Stored();
        Assert.Equal(2, notices.Count);
        var anonymous = Assert.Single(notices, static m => m.To == "first.move@example.com");
        Assert.Equal(string.Empty, anonymous.ToName);
        foreach (var body in new[] { anonymous.Text, anonymous.Html, anonymous.Subject })
        {
            Assert.DoesNotContain("second.move@example.com", body, StringComparison.Ordinal);
            Assert.DoesNotContain(_world.Admin.LastName, body, StringComparison.Ordinal);
            Assert.DoesNotContain(_world.Admin.FirstName, body, StringComparison.Ordinal);
        }

        // A change of nothing but the case keeps a proved address proved.
        Reload(_world.Admin).EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.True((await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "Second.Move@example.com", null, _identity.ValidCode)))).IsSuccess);
        Assert.True(Reload(_world.Admin).EmailConfirmed);
    }

    [Fact]
    public async Task A_changed_address_is_confirmed_with_the_code_e_mailed_to_it()
    {
        // Review R1-X01: the owner proves a changed address with a code e-mailed to it, which names nobody.
        var person = Unproven(_world.EmployeeA, "new.mailbox@example.com");
        var me = AsConfirming(person);

        var sent = (await me.SendAsync(new SendEmailConfirmationCommand())).Ok();
        Assert.InRange(sent.ExpiresAt, _clock.GetUtcNow() + EmailConfirmations.Lifetime - TimeSpan.FromSeconds(1), _clock.GetUtcNow() + EmailConfirmations.Lifetime);
        var mail = Assert.Single(_world.Emails.Sent);
        Assert.Equal(("new.mailbox@example.com", string.Empty), (mail.To, mail.ToName));
        Assert.DoesNotContain(person.LastName, mail.Text, StringComparison.Ordinal);
        Assert.Contains(AuditActions.EmailConfirmationSent, _audit.Actions());
        var code = CodeIn(mail.Text);

        var wrong = await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, code == "000000" ? "111111" : "000000"));
        Assert.Equal(EmailCodeRefusal.WrongCode, wrong.Error?.Code);
        Assert.False(Fresh(person).EmailConfirmed);
        Assert.Equal(0, Fresh(person).AccessFailedCount);

        var right = await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, $" {code[..3]}-{code[3..]} "));
        Assert.True(right.IsSuccess, right.Error?.Message);
        var confirmed = Fresh(person);
        Assert.True(confirmed.EmailConfirmed);
        Assert.Equal(0, confirmed.AccessFailedCount);
        Assert.Contains(AuditActions.EmailConfirmed, _audit.Actions());
        Assert.True((await AsConfirming(person).SendAsync(new GetProfileQuery())).Ok().EmailConfirmed);

        // Proved: no further code, and the same code again changes nothing.
        Assert.Equal(SendEmailConfirmationHandler.AlreadyConfirmedCode, (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Error?.Code);
        Assert.True((await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, code))).IsSuccess);
        Assert.Single(_world.Emails.Sent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_code_confirms_nothing_for_a_sign_in_that_was_ended_meanwhile(bool blocked)
    {
        // Review R1-A02: the request was authenticated before an administrator ended the sessions (or blocked the account),
        // and its statement still marked the address as proved.
        var person = Unproven(_world.EmployeeA, "ended@example.com");
        person.SecurityStamp = "STAMP";
        var family = new RefreshTokenFamily(person.Id, [1], "STAMP", "mfa", false, _clock.GetUtcNow(), _clock.GetUtcNow().AddHours(1), null, null);
        _world.Master.RefreshTokenFamilies.Add(family);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var services = AsConfirming(person);
        services.Get<AccountSaves>().Authenticated(person.Id, family.Id);
        var sent = (await services.SendAsync(new SendEmailConfirmationCommand())).Ok();
        var code = CodeIn(Assert.Single(_world.Emails.Sent).Text);
        await ChangeElsewhereAsync(person.Id, account =>
        {
            account.SetActive(!blocked);
            account.SecurityStamp = blocked ? "STAMP" : "ADMINISTRATOR";
        });

        await Assert.ThrowsAsync<SignInEndedException>(() => services.SendAsync(new ConfirmEmailCommand(sent.Token, code)));

        Assert.False(Fresh(person).EmailConfirmed);
        Assert.DoesNotContain(AuditActions.EmailConfirmed, _audit.Actions());

        // While it stands the same code confirms.
        await ChangeElsewhereAsync(person.Id, static account =>
        {
            account.SetActive(true);
            account.SecurityStamp = "STAMP";
        });
        Assert.True((await services.SendAsync(new ConfirmEmailCommand(sent.Token, code))).IsSuccess);
        Assert.True(Fresh(person).EmailConfirmed);
    }

    [Fact]
    public async Task Review13_R1_a_sign_in_that_was_ended_compares_and_counts_no_code()
    {
        // Review R1-B02: the code was counted and compared before the question, so a sign-in that had just been ended used up
        // the owner's attempts and learned from the answer whether its code was right.
        var person = Unproven(_world.EmployeeA, "ended-guess@example.com");
        person.SecurityStamp = "STAMP";
        var family = new RefreshTokenFamily(person.Id, [1], "STAMP", "mfa", false, _clock.GetUtcNow(), _clock.GetUtcNow().AddHours(1), null, null);
        _world.Master.RefreshTokenFamilies.Add(family);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var services = AsConfirming(person);
        services.Get<AccountSaves>().Authenticated(person.Id, family.Id);
        var sent = (await services.SendAsync(new SendEmailConfirmationCommand())).Ok();
        var code = CodeIn(Assert.Single(_world.Emails.Sent).Text);
        await ChangeElsewhereAsync(person.Id, static account => account.SecurityStamp = "ADMINISTRATOR");

        await Assert.ThrowsAsync<SignInEndedException>(() => services.SendAsync(new ConfirmEmailCommand(sent.Token, code == "000000" ? "111111" : "000000")));

        Assert.Empty(await _world.Master.Set<SignInGuard>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken));
        Assert.DoesNotContain(AuditActions.SignInFailed, _audit.Actions());
        Assert.False(Fresh(person).EmailConfirmed);
    }

    [Fact]
    public async Task A_code_confirms_only_its_account_the_address_it_went_to_and_for_ten_minutes()
    {
        var person = Unproven(_world.EmployeeA, "mine@example.com");
        var other = Unproven(_world.EmployeeB, "theirs@example.com");
        var sent = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var code = CodeIn(Assert.Single(_world.Emails.Sent).Text);

        // Another account, a changed token, garbage.
        Assert.Equal(EmailCodeRefusal.StaleCode, (await AsConfirming(other).SendAsync(new ConfirmEmailCommand(sent.Token, code))).Error?.Code);
        var tampered = sent.Token[..^3] + (sent.Token[^3] == 'A' ? 'B' : 'A') + sent.Token[^2..];
        Assert.Equal(EmailCodeRefusal.StaleCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(tampered, code))).Error?.Code);
        Assert.Equal(EmailCodeRefusal.StaleCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand("not a token", code))).Error?.Code);

        // The address changed since the code was sent: the code proves the former one, not this.
        Fresh(person).ChangeEmail("moved.again@example.com");
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        Assert.Equal(EmailCodeRefusal.StaleCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, code))).Error?.Code);

        // A code for the address it holds now expires after ten minutes.
        var again = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var newest = CodeIn(_world.Emails.Sent[^1].Text);
        _clock.Advance(EmailConfirmations.Lifetime);
        Assert.Equal(EmailCodeRefusal.StaleCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(again.Token, newest))).Error?.Code);

        Assert.False(Fresh(person).EmailConfirmed);
        Assert.False(Fresh(other).EmailConfirmed);
        Assert.Equal(0, Fresh(person).AccessFailedCount);
        Assert.DoesNotContain(AuditActions.EmailConfirmed, _audit.Actions());
    }

    [Fact]
    public async Task Wrong_codes_are_counted_by_a_guard_of_their_own_before_they_are_compared()
    {
        // Every code is reserved before it is compared (review R1-Q01; the parallel counting of the guard is tested in
        // SignInGuardTests): five wrong ones lock the confirmation, and then even the right code is not compared. Review
        // R1-Y03: they counted toward the lockout of the sign-in's second factor, so wrong confirmation codes locked the
        // owner out of signing in; the sign-in's count stays untouched now.
        var person = Unproven(_world.EmployeeA, "guessed@example.com");
        Fresh(person).LockoutEnabled = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var sent = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var code = CodeIn(Assert.Single(_world.Emails.Sent).Text);
        var wrongCode = code == "000000" ? "111111" : "000000";

        var wrong = new List<Result>();
        for (var i = 0; i < 8; i++)
        {
            wrong.Add(await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, wrongCode)));
        }

        Assert.Equal(5, wrong.Count(static r => r.Error?.Code == EmailCodeRefusal.WrongCode));
        Assert.Equal(3, wrong.Count(static r => r.Error?.Code == StepUpRefusal.TooManyAttemptsCode));
        var locked = await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, code));
        Assert.Equal(StepUpRefusal.TooManyAttemptsCode, locked.Error?.Code);
        Assert.Equal(ErrorType.TooManyRequests, locked.Failure());
        Assert.False(Fresh(person).EmailConfirmed);

        // The sign-in is not locked, and the lock of the confirmation is audited (review R1-W04).
        var account = Fresh(person);
        Assert.Equal(0, account.AccessFailedCount);
        Assert.Null(account.LockoutEnd);
        var lockedOut = Assert.Single(_audit.Entries, static e => e.Action == AuditActions.LockedOut);
        Assert.StartsWith("Підтвердження адреси.", lockedOut.Details, StringComparison.Ordinal);

        // The lock ends after an hour: the right code of a new token confirms then.
        _clock.Advance(EmailCodeRefusal.Limits.Lockout);
        var again = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var newest = CodeIn(_world.Emails.Sent[^1].Text);
        Assert.True((await AsConfirming(person).SendAsync(new ConfirmEmailCommand(again.Token, newest))).IsSuccess);
        Assert.True(Fresh(person).EmailConfirmed);
    }

    [Fact]
    public async Task The_code_e_mailed_before_the_last_one_still_confirms_while_it_is_in_force()
    {
        // Review R1-Y03: asking for a new code made the one already on its way worthless, so an e-mail that arrived late
        // opened nothing. The browser sends the token it holds, and the new token accepts the last two codes.
        var late = Unproven(_world.EmployeeA, "late.mail@example.com");
        var first = (await AsConfirming(late).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var firstCode = CodeIn(_world.Emails.Sent[^1].Text);
        _clock.Advance(TimeSpan.FromMinutes(6));
        var second = (await AsConfirming(late).SendAsync(new SendEmailConfirmationCommand(first.Token))).Ok();
        Assert.True((await AsConfirming(late).SendAsync(new ConfirmEmailCommand(second.Token, firstCode))).IsSuccess);
        Assert.True(Fresh(late).EmailConfirmed);

        // Only the last two: the first of three codes no longer confirms.
        var person = Unproven(_world.EmployeeB, "three.codes@example.com");
        var one = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var oneCode = CodeIn(_world.Emails.Sent[^1].Text);
        var two = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand(one.Token))).Ok();
        var twoCode = CodeIn(_world.Emails.Sent[^1].Text);
        var three = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand(two.Token))).Ok();
        var threeCode = CodeIn(_world.Emails.Sent[^1].Text);
        if (oneCode != twoCode && oneCode != threeCode)
        {
            Assert.Equal(EmailCodeRefusal.WrongCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(three.Token, oneCode))).Error?.Code);
        }

        // A token of another account carries nothing into this one's.
        var foreign = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand(first.Token))).Ok();
        var foreignCode = CodeIn(_world.Emails.Sent[^1].Text);
        if (firstCode != foreignCode)
        {
            Assert.Equal(EmailCodeRefusal.WrongCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(foreign.Token, firstCode))).Error?.Code);
        }

        Assert.False(Fresh(person).EmailConfirmed);
        Assert.True((await AsConfirming(person).SendAsync(new ConfirmEmailCommand(three.Token, twoCode))).IsSuccess);
        Assert.True(Fresh(person).EmailConfirmed);
    }

    [Fact]
    public async Task A_previous_code_out_of_force_confirms_nothing()
    {
        var person = Unproven(_world.EmployeeA, "slow.mail@example.com");
        var first = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var firstCode = CodeIn(_world.Emails.Sent[^1].Text);
        _clock.Advance(TimeSpan.FromMinutes(6));
        var second = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand(first.Token))).Ok();
        var secondCode = CodeIn(_world.Emails.Sent[^1].Text);
        _clock.Advance(TimeSpan.FromMinutes(5));

        if (firstCode != secondCode)
        {
            Assert.Equal(EmailCodeRefusal.WrongCode, (await AsConfirming(person).SendAsync(new ConfirmEmailCommand(second.Token, firstCode))).Error?.Code);
        }

        Assert.True((await AsConfirming(person).SendAsync(new ConfirmEmailCommand(second.Token, secondCode))).IsSuccess);
    }

    [Fact]
    public async Task A_code_pasted_with_unicode_spaces_or_dashes_is_read()
    {
        // Review R6-Y05: only the ASCII space and hyphen were removed, so a code copied from an e-mail with a no-break,
        // thin or zero-width space or an en dash was refused as wrong (and counted).
        var person = Unproven(_world.EmployeeA, "pasted@example.com");
        var sent = (await AsConfirming(person).SendAsync(new SendEmailConfirmationCommand())).Ok();
        var code = CodeIn(Assert.Single(_world.Emails.Sent).Text);

        var pasted = " " + code[..3] + " –​" + code[3..] + " ";
        Assert.True((await AsConfirming(person).SendAsync(new ConfirmEmailCommand(sent.Token, pasted))).IsSuccess);
        Assert.True(Fresh(person).EmailConfirmed);
    }

    [Fact]
    public void A_typed_code_keeps_nothing_but_what_is_neither_space_separator_nor_dash()
    {
        Assert.Equal("123456", EmailConfirmations.Normalize(" 123 456　"));
        Assert.Equal("123456", EmailConfirmations.Normalize("123‑456‍"));
        Assert.Equal("12a456", EmailConfirmations.Normalize("12a 456"));
        var confirmation = new EmailConfirmation(Guid.NewGuid(), "a@example.com", "123456", DateTimeOffset.UnixEpoch);
        Assert.False(EmailConfirmations.Matches(confirmation, "１２３４５６", DateTimeOffset.UnixEpoch));
        Assert.True(EmailConfirmations.Matches(confirmation, "123 456", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Codes_are_limited_per_person()
    {
        var options = new ProfileRateLimitOptions();
        Assert.Equal(5, options.EmailConfirmations);
        var person = new Microsoft.AspNetCore.Http.DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim("sub", _world.EmployeeA.Id.ToString())], "Jwt")),
        };
        Assert.Equal($"email-confirmations:{_world.EmployeeA.Id}", PersonRateLimits.Within(person, ProfileRateLimitPolicies.EmailConfirmations, options.EmailConfirmations, TimeSpan.FromHours(1)).PartitionKey);
    }

    [Fact]
    public async Task Changing_ones_own_address_closes_the_activation_requests_of_the_former_one()
    {
        // Review R1-W01: a code e-mailed to the former address must open nothing once the owner moved the account away.
        using var outbox = new RealEmailOutbox(_world.Master);
        var now = DateTimeOffset.UtcNow;
        var request = new ActivationChallenge(AccountActivationService.HashEmail(_world.Admin.Email!.ToUpperInvariant()), _world.Admin.Id, [1], now, now.AddMinutes(10));
        _world.Master.Set<ActivationChallenge>().Add(request);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "moved.away@example.com", null, _identity.ValidCode)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.NotNull((await _world.Master.Set<ActivationChallenge>().AsNoTracking().SingleAsync(r => r.Id == request.Id, TestContext.Current.CancellationToken)).CodeEndedAt);
    }

    [Fact]
    public async Task The_profile_is_changed_on_the_account_as_the_step_up_left_it()
    {
        // Review R1-Y04: the handler decided the names before the check of the authenticator code, which may read the
        // account again (a parallel attempt, an administrator's change), and wrote the values it had decided over it.
        _identity.DuringVerification = async user =>
        {
            await ChangeElsewhereAsync(user.Id, static other => other.UpdatePersonalData("Змінено-Деінде", other.FirstName, other.MiddleName, "+380441112233"));
            await _world.Master.Entry(user).ReloadAsync(TestContext.Current.CancellationToken);
        };

        var result = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, "Петро", null, "moved.after.check@example.com", "+380501112233", _identity.ValidCode)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = Fresh(_world.Admin);
        Assert.Equal("Змінено-Деінде", stored.LastName);
        Assert.Equal("Петро", stored.FirstName);
        Assert.Equal("moved.after.check@example.com", stored.Email);
        Assert.Equal("+380501112233", stored.PhoneNumber);
    }

    [Fact]
    public async Task A_profile_change_that_lost_a_race_is_made_again_on_the_account_as_it_is_now()
    {
        // Review R1-Y04: the whole change is made again after a lost race, decided on the account read again, and audited
        // once; the notice queued by the lost attempt is not written twice.
        Reload(_world.Admin).EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var previous = _world.Admin.Email!;
        _identity.BeforeSave = async attempt =>
        {
            if (attempt == 1)
            {
                await ChangeElsewhereAsync(_world.Admin.Id, static other => other.UpdatePersonalData("Паралельна", other.FirstName, other.MiddleName, other.PhoneNumber));
            }
        };

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, "Петро", null, "raced.move@example.com", null, _identity.ValidCode)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = Fresh(_world.Admin);
        Assert.Equal(("Паралельна", "Петро", "raced.move@example.com"), (stored.LastName, stored.FirstName, stored.Email));
        Assert.Equal(2, _identity.Calls.Count(static c => c.StartsWith("Update ", StringComparison.Ordinal)));
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);
        Assert.Equal(previous, Assert.Single(outbox.Stored()).To);
    }

    [Fact]
    public async Task An_address_changed_elsewhere_during_the_change_is_not_moved_back_without_the_code()
    {
        // The request keeps the address it read (no code asked), but an administrator changed it meanwhile: keeping it now
        // would move it back, which only the authenticator's code allows.
        var kept = _world.Admin.Email;
        _identity.BeforeSave = async attempt =>
        {
            if (attempt == 1)
            {
                await ChangeElsewhereAsync(_world.Admin.Id, static other =>
                {
                    other.ChangeEmail("set.by.administrator@example.com");
                    other.NormalizedEmail = "SET.BY.ADMINISTRATOR@EXAMPLE.COM";
                });
            }
        };

        var result = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, "Петро", null, kept, null)));

        Assert.Equal(RequiresStepUpAttribute.ErrorCode, result.Error?.Code);
        Assert.Equal("set.by.administrator@example.com", Fresh(_world.Admin).Email);
    }

    [Fact]
    public async Task A_refused_e_mail_change_leaves_no_notice_behind()
    {
        using var outbox = new RealEmailOutbox(_world.Master);
        _identity.Outcome = Error.Validation("Не вдалося.");

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "moved@example.com", null, _identity.ValidCode)));

        Assert.False(result.IsSuccess);
        Assert.Equal(0, outbox.Pending());
        Assert.Empty(outbox.Stored());
    }

    [Fact]
    public async Task An_administrator_changes_their_names_and_e_mail()
    {
        var withoutCode = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(" Петренко ", "Петро", " ", "Petro@Example.com ", null)));
        var result = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(" Петренко ", "Петро", " ", "Petro@Example.com ", null, _identity.ValidCode)));

        Assert.Equal(ErrorType.Validation, withoutCode.Failure());
        Assert.True(result.IsSuccess);
        var admin = Reload(_world.Admin);
        Assert.Equal("Петренко", admin.LastName);
        Assert.Null(admin.MiddleName);
        Assert.Equal("petro@example.com", admin.Email);
        Assert.Equal(admin.Email, admin.UserName);
        Assert.Contains(AuditActions.UserUpdated, _audit.Actions());
    }

    [Fact]
    public async Task The_e_mail_must_be_valid_and_free()
    {
        var admin = As(_world.Admin);

        Assert.Equal(ErrorType.Validation, (await admin.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "not an e-mail", null)))).Failure());
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, _world.EmployeeB.Email, null, _identity.ValidCode)))).Failure());
    }

    [Fact]
    public async Task Without_the_right_code_a_free_and_a_taken_address_answer_alike()
    {
        // Review SF-1: the address was looked up before the code, so an open session listed the accounts of the cabinet.
        var hr = As(_world.AddPerson("own.hr@example.com", (_world.AHr, _world.Hr, true)));

        var free = await hr.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "free@example.com", null)));
        var elsewhere = await hr.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, _world.EmployeeB.Email, null)));
        var own = await hr.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, _world.EmployeeA.Email, null, "000000")));

        Assert.Equal(RequiresStepUpAttribute.ErrorCode, free.Error?.Code);
        Assert.Equal(free.Error, elsewhere.Error);
        Assert.Equal(free.Error, own.Error);
        Assert.DoesNotContain(AuditActions.UserAddressesRefused, _audit.Actions());
    }

    [Fact]
    public async Task With_the_right_code_a_taken_address_answers_as_on_the_card_and_shares_its_daily_limit()
    {
        var person = _world.AddPerson("own.hr@example.com", (_world.AHr, _world.Hr, true));
        var hr = _world.As(person, services =>
        {
            _identity.Register(services);
            _audit.Register(services);
            services.AddSingleton(Options.Create(new RateLimitOptions { ForeignAddresses = 1 }));
        });

        // One of the people of the administrator's own organization may be named; one of another only refused.
        Assert.Equal("Користувач із такою електронною поштою вже існує.", (await hr.SendAsync(Change(_world.EmployeeA.Email!))).Error?.Message);
        var refused = await hr.SendAsync(Change(_world.EmployeeB.Email!));
        Assert.Equal((ErrorType.Conflict, AccountAddresses.UnavailableCode), (refused.Failure(), refused.Error?.Code));
        Assert.DoesNotContain("@", Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserAddressesRefused).Details, StringComparison.Ordinal);

        // The day is spent, here and on the card of a user: the very rule and counter of both.
        Assert.Equal(AccountAddresses.TooManyCode, (await hr.SendAsync(Change(_world.EmployeeB.Email!))).Error?.Code);
        Assert.Equal(AccountAddresses.TooManyCode, (await hr.SendAsync(Change("free@example.com"))).Error?.Code);
        var scope = await hr.Get<IAccessScope>().GetAdministrationScopeAsync(Permissions.Users.Manage, TestContext.Current.CancellationToken);
        Assert.Equal(AccountAddresses.TooManyCode, (await hr.Get<AccountAddresses>().CheckLimitAsync(scope, TestContext.Current.CancellationToken))?.Code);

        UpdateProfileCommand Change(string email) => new(new ProfileUpdateRequestDto(null, null, null, email, null, _identity.ValidCode));
    }

    [Fact]
    public async Task A_refusal_of_the_identity_validators_is_returned()
    {
        _identity.Outcome = Error.Validation("Недопустима пошта.");

        var result = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, "Нове", null, null, null)));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task An_empty_first_name_is_refused()
    {
        var result = await As(_world.Admin).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, " ", null, null, null)));

        Assert.Equal(ErrorType.Validation, result.Failure());
    }

    [Fact]
    public async Task New_recovery_codes_need_an_enrolled_authenticator_and_its_current_code()
    {
        Assert.Equal(ErrorType.Validation, (await As(_world.EmployeeA).SendAsync(new RegenerateRecoveryCodesCommand("123456"))).Failure());

        _world.EmployeeA.TwoFactorEnabled = true;
        _world.Db.SaveChanges();
        Assert.Equal(ErrorType.Validation, (await As(_world.EmployeeA).SendAsync(new RegenerateRecoveryCodesCommand("000000"))).Failure());
        Assert.Contains(AuditActions.SignInFailed, _audit.Actions());

        var codes = (await As(_world.EmployeeA).SendAsync(new RegenerateRecoveryCodesCommand("123456"))).Ok();
        Assert.Equal(2, codes.Count);
        Assert.Contains(AuditActions.RecoveryCodesGenerated, _audit.Actions());
        Assert.Equal("Резервні коди КОД створено наново", Assert.Single(_world.Emails.Sent).Subject);
    }

    [Fact]
    public async Task The_owner_replaces_the_authenticator_with_a_code_of_the_present_one_and_one_of_the_new()
    {
        Assert.Equal(ErrorType.Validation, (await AsReplacing().SendAsync(new StartReplacingAuthenticatorCommand("123456"))).Failure());
        _world.EmployeeA.TwoFactorEnabled = true;
        _world.Master.SaveChanges();
        Assert.Equal("code_invalid", (await AsReplacing().SendAsync(new StartReplacingAuthenticatorCommand("000000"))).Error?.Code);
        Assert.DoesNotContain(_identity.Calls, static c => c.StartsWith("ReplaceAuthenticator", StringComparison.Ordinal));

        var draft = (await AsReplacing().SendAsync(new StartReplacingAuthenticatorCommand("123 456"))).Ok();
        Assert.Contains("JBSW", draft.Setup.SharedKey, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_world.Emails.Sent);
        Assert.Equal("code_invalid", (await AsReplacing().SendAsync(new ReplaceAuthenticatorCommand(draft.Token, "000000"))).Error?.Code);

        Assert.Equal(2, (await AsReplacing().SendAsync(new ReplaceAuthenticatorCommand(draft.Token, "123456"))).Ok().Count);

        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.AuthenticatorReplaced);
        var notice = Assert.Single(_world.Emails.Sent);
        Assert.Equal((_world.EmployeeA.Email, "До облікового запису КОД підключено новий автентифікатор"), (notice.To, notice.Subject));
        Assert.DoesNotContain("JBSW", notice.Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_recovery_code_stands_in_for_a_lost_phone_and_the_owner_is_told()
    {
        _world.EmployeeA.TwoFactorEnabled = true;
        _world.Master.SaveChanges();

        var result = await AsReplacing().SendAsync(new StartReplacingAuthenticatorCommand(_identity.ValidRecoveryCode));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Contains(AuditActions.RecoveryCodeUsed, _audit.Actions());
        Assert.Equal("Використано резервний код КОД", Assert.Single(_world.Emails.Sent).Subject);
    }

    [Fact]
    public async Task The_confirmation_of_a_replacement_is_its_owners_and_lasts_a_quarter_of_an_hour()
    {
        _world.EmployeeA.TwoFactorEnabled = true;
        _world.EmployeeB.TwoFactorEnabled = true;
        _world.Master.SaveChanges();
        var draft = (await AsReplacing().SendAsync(new StartReplacingAuthenticatorCommand("123456"))).Ok();

        var stranger = await AsReplacing(_world.EmployeeB).SendAsync(new ReplaceAuthenticatorCommand(draft.Token, "123456"));
        var nonsense = await AsReplacing().SendAsync(new ReplaceAuthenticatorCommand("nonsense", "123456"));
        _clock.Advance(AuthenticatorDrafts.Lifetime);
        var late = await AsReplacing().SendAsync(new ReplaceAuthenticatorCommand(draft.Token, "123456"));

        Error?[] refusals = [stranger.Error, nonsense.Error, late.Error];
        Assert.All(refusals, static e => Assert.Equal("authenticator_draft_expired", e?.Code));
        Assert.DoesNotContain(_identity.Calls, static c => c.StartsWith("ReplaceAuthenticator", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_passkey_is_not_removed_without_a_fresh_confirmation()
    {
        // Audit AUTH-04: whoever sat down at an open session took the owner's passkeys away.
        var services = _world.As(_world.EmployeeA, static s => s.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false }));

        var result = await services.SendAsync(new RemovePasskeyCommand(Guid.CreateVersion7()));

        Assert.Equal(ErrorType.Forbidden, result.Failure());
        Assert.Equal("step_up_required", result.Error?.Code);
    }

    [Fact]
    public async Task Recovery_codes_that_could_not_be_saved_are_no_empty_success()
    {
        _world.EmployeeA.TwoFactorEnabled = true;
        _world.Db.SaveChanges();
        _world.Master.SaveChanges();
        _identity.NewRecoveryCodes = [];

        var result = await As(_world.EmployeeA).SendAsync(new RegenerateRecoveryCodesCommand("123456"));

        Assert.Equal(ErrorType.Conflict, result.Failure());
        Assert.DoesNotContain(AuditActions.RecoveryCodesGenerated, _audit.Actions());
    }

    [Fact]
    public async Task Signing_out_elsewhere_ends_the_other_sessions_and_is_audited()
    {
        Assert.True((await As(_world.EmployeeA).SendAsync(new SignOutEverywhereCommand())).IsSuccess);

        // The change that keeps this browser (review R1-A03), not an administrator's end of every session.
        Assert.Equal([$"EndOtherSessions {_world.EmployeeA.Email}"], _identity.Calls);
        Assert.Contains(AuditActions.SessionRevoked, _audit.Actions());
    }

    [Fact]
    public async Task A_new_photo_replaces_the_previous_one()
    {
        var first = (await As(_world.EmployeeA).SendAsync(new SetProfilePhotoCommand(Photo(), null))).Ok();
        var second = (await As(_world.EmployeeA).SendAsync(new SetProfilePhotoCommand(Photo(), new ImageCrop(0.1, 0.1, 0.5, 0.5)))).Ok();

        Assert.NotEqual(first, second);
        Assert.Equal(second, Reload(_world.EmployeeA).PhotoId);
        Assert.DoesNotContain(first, _world.Storage.Stored);
        Assert.Contains(second, _world.Storage.Stored);
        Assert.Contains(AuditActions.ProfilePhotoChanged, _audit.Actions());
    }

    [Fact]
    public async Task A_file_the_image_processor_cannot_read_is_refused()
    {
        var result = await As(_world.EmployeeA).SendAsync(new SetProfilePhotoCommand(new FileUpload(new MemoryStream([0, 1, 2, 3]), "notes.png", "image/png", 4), null));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Null(Reload(_world.EmployeeA).PhotoId);
    }

    [Fact]
    public async Task The_profile_shows_the_taxpayer_number_whether_it_is_confirmed_and_who_may_enter_it()
    {
        var employee = (await As(_world.EmployeeA).SendAsync(new GetProfileQuery())).Ok();
        Assert.Equal(_world.EmployeeA.TaxNumber, employee.TaxNumber);
        Assert.False(employee.TaxNumberConfirmed);
        Assert.False(employee.CanEditTaxNumber);

        var stored = Reload(_world.Admin);
        _world.Master.Entry(stored).Property(static u => u.TaxNumberConfirmedAt).CurrentValue = DateTimeOffset.UtcNow;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var administrator = (await As(_world.Admin).SendAsync(new GetProfileQuery())).Ok();
        Assert.True(administrator.TaxNumberConfirmed);
        Assert.True(administrator.CanEditTaxNumber);
    }

    [Fact]
    public async Task A_platform_administrator_enters_their_own_number_and_must_confirm_it_again()
    {
        var stored = Reload(_world.Admin);
        _world.Master.Entry(stored).Property(static u => u.TaxNumberConfirmedAt).CurrentValue = DateTimeOffset.UtcNow;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand(" 1234567899 "));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var admin = Reload(_world.Admin);
        Assert.Equal("1234567899", admin.TaxNumber);
        Assert.Null(admin.TaxNumberConfirmedAt);
        var entry = Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);
        Assert.DoesNotContain("1234567899", entry.Details ?? string.Empty, StringComparison.Ordinal);
        var profile = (await As(_world.Admin).SendAsync(new GetProfileQuery())).Ok();
        Assert.Equal("1234567899", profile.TaxNumber);
        Assert.False(profile.TaxNumberConfirmed);

        // The same number again changes nothing; an empty one removes it.
        Assert.True((await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand("1234567899"))).IsSuccess);
        Assert.True((await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand(" "))).IsSuccess);
        Assert.Null(Reload(_world.Admin).TaxNumber);
    }

    [Fact]
    public async Task A_number_saved_over_a_parallel_change_is_audited_once_and_never_over_another_number()
    {
        _identity.BeforeSave = attempt => attempt == 1
            ? ChangeElsewhereAsync(_world.Admin.Id, static other => other.UpdatePersonalData("Паралельна", other.FirstName, other.MiddleName, other.PhoneNumber))
            : Task.CompletedTask;

        var result = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand("1234567899"));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var stored = Fresh(_world.Admin);
        Assert.Equal(("Паралельна", "1234567899"), (stored.LastName, stored.TaxNumber));
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);

        // Another administrator entered another number meanwhile: what this one saw is no longer so.
        _identity.BeforeSave = attempt => attempt == 1 ? ChangeElsewhereAsync(_world.Admin.Id, static other => other.SetTaxNumber("3000011113")) : Task.CompletedTask;

        var stale = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand(null));

        Assert.Equal(ErrorType.Conflict, stale.Failure());
        Assert.Equal("3000011113", Fresh(_world.Admin).TaxNumber);
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);
    }

    [Fact]
    public async Task Nobody_else_enters_their_own_number()
    {
        var before = Reload(_world.HrA).TaxNumber;

        var result = await As(_world.HrA).SendAsync(new UpdateProfileTaxNumberCommand("1234567899"));

        Assert.Equal(ErrorType.Forbidden, result.Failure());
        Assert.Equal(before, Reload(_world.HrA).TaxNumber);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_number_without_its_check_digit_or_held_by_another_account_is_refused()
    {
        var before = Reload(_world.Admin).TaxNumber;

        var invalid = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand("1234567890"));
        var letters = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand("12345abcde"));
        var taken = await As(_world.Admin).SendAsync(new UpdateProfileTaxNumberCommand(_world.EmployeeB.TaxNumber));

        Assert.Equal(ErrorType.Validation, invalid.Failure());
        Assert.Equal(ErrorType.Validation, letters.Failure());
        Assert.Equal(ErrorType.Conflict, taken.Failure());
        Assert.Equal("tax_number_taken", taken.Error?.Code);
        Assert.Equal(before, Reload(_world.Admin).TaxNumber);
        Assert.Empty(_audit.Entries);
    }

    /// <summary>
    /// A small PNG file.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Photo() => new(new MemoryStream([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]), "me.png", "image/png", 7);

    /// <summary>
    /// The code an e-mail carries: its six digits.
    /// </summary>
    /// <param name="text">The plain text of the e-mail.</param>
    /// <returns>The code.</returns>
    private static string CodeIn(string text) => Regex.Match(text, @"\b\d{6}\b").Value;

    /// <summary>
    /// The services of a user with the scripted identity service, the recorded audit and the real e-mail outbox.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="outbox">The real outbox.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user, RealEmailOutbox outbox) => _world.As(user, services =>
    {
        _identity.Register(services);
        _audit.Register(services);
        outbox.Register(services);
    });

    /// <summary>
    /// The services of a person who replaces their authenticator: the scripted identity service, the shared Data Protection
    /// keys and clock, the recorded audit and e-mails.
    /// </summary>
    /// <param name="user">The person (employee A when not given).</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services AsReplacing(User? user = null) => _world.As(user ?? _world.EmployeeA, services =>
    {
        _identity.Register(services);
        Confirming(services);
    });

    /// <summary>
    /// The services of a user with what the confirmation of an address needs: the real lockout, the shared Data
    /// Protection keys and clock, the recorded audit and e-mails.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services AsConfirming(User user) => _world.As(user, Confirming);

    /// <summary>
    /// Registers what the confirmation of an address needs.
    /// </summary>
    /// <param name="services">The services.</param>
    private void Confirming(IServiceCollection services)
    {
        _audit.Register(services);
        services.AddSingleton(_protection);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddSingleton(Options.Create(new IdentityOptions()));
        services.AddSingleton(Options.Create(new AccountLockoutOptions()));
        services.AddScoped<AccountLockout>();
    }

    /// <summary>
    /// Changes an account in a context of its own, as another request does, with a new concurrency stamp.
    /// </summary>
    /// <param name="id">The account.</param>
    /// <param name="change">The change.</param>
    /// <returns>A task.</returns>
    private async Task ChangeElsewhereAsync(Guid id, Action<User> change)
    {
        await using var other = new MasterDbContext(_database.MasterOptions);
        var account = await other.Users.SingleAsync(u => u.Id == id, TestContext.Current.CancellationToken);
        change(account);
        account.ConcurrencyStamp = Guid.NewGuid().ToString();
        await other.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Moves a person to an address nobody proved yet and saves it.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="email">The new address.</param>
    /// <returns>The account, tracked.</returns>
    private User Unproven(User user, string email)
    {
        var account = Reload(user);
        account.ChangeEmail(email);
        account.NormalizedEmail = email.ToUpperInvariant();
        _world.Master.SaveChanges();
        return account;
    }

    /// <summary>
    /// Reads a user as the database holds it now (statements that bypass the change tracker included).
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The current state, tracked.</returns>
    private User Fresh(User user)
    {
        var account = Reload(user);
        _world.Master.Entry(account).Reload();
        return account;
    }

    /// <summary>
    /// The services of a user with the scripted identity service and the recorded audit.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services As(User user) => _world.As(user, services =>
    {
        _identity.Register(services);
        _audit.Register(services);
    });

    /// <summary>
    /// Reads a user again from the database.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns>The current state.</returns>
    private User Reload(User user) => _world.Master.Users.Single(u => u.Id == user.Id);
}
