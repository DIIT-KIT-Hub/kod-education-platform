using Microsoft.EntityFrameworkCore;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.Identity.Profile.Commands.RegenerateRecoveryCodes;
using ODC.Modules.Identity.Profile.Commands.SetProfilePhoto;
using ODC.Modules.Identity.Profile.Commands.SignOutEverywhere;
using ODC.Modules.Identity.Profile.Commands.UpdateProfile;
using ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;
using ODC.Modules.Identity.Profile.Queries.GetProfile;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Media;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.UnitTests.Modules.Identity;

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
    /// The identity service the tests script.
    /// </summary>
    private readonly ScriptedIdentity _identity;

    /// <summary>
    /// The recorded audit events.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ProfileTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public ProfileTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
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
        Assert.Equal("+380501112233", Reload(_world.EmployeeA).PhoneNumber);
        Assert.Empty(_identity.Calls);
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
        using var outbox = new RealEmailOutbox(_world.Master);
        var previous = _world.Admin.Email!;

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, "moved@example.com", null, _identity.ValidCode)));

        Assert.True(result.IsSuccess);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.Email)) && save.Notices == 1);
        Assert.Equal(previous, Assert.Single(outbox.Stored()).To);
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
        Assert.Equal(ErrorType.Conflict, (await admin.SendAsync(new UpdateProfileCommand(new ProfileUpdateRequestDto(null, null, null, _world.EmployeeB.Email, null)))).Failure());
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
    }

    [Fact]
    public async Task Signing_out_elsewhere_ends_the_other_sessions_and_is_audited()
    {
        Assert.True((await As(_world.EmployeeA).SendAsync(new SignOutEverywhereCommand())).IsSuccess);

        Assert.Contains($"InvalidateSessions {_world.EmployeeA.Email}", _identity.Calls);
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
