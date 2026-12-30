using System.Text;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Identity.Auth.Activation.Domain;
using ODC.Modules.Identity.Auth.Activation.Services;
using ODC.Modules.People.Users.Commands.ResetUserAuthenticator;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.RevokeUserSessions;
using ODC.Modules.People.Users.Commands.SendUserInvitation;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UnlockUser;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Modules.People.Users.Queries.GetUserImportTemplate;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// The security actions on another account (authenticator reset, ending all sign-ins, invitations) and the
/// spreadsheet export and import template: each within the administrator's organizations only, a shared account only
/// by someone whose scope covers it whole.
/// </summary>
public sealed class UserSecurityTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The column of an exported file with the address.
    /// </summary>
    private const int Email = 0;

    /// <summary>
    /// The column with the code of the unit.
    /// </summary>
    private const int UnitCode = 5;

    /// <summary>
    /// The column with the state of the account.
    /// </summary>
    private const int Status = 8;

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The test databases.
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
    /// Initializes a new instance of the <see cref="UserSecurityTests"/> class.
    /// </summary>
    /// <param name="database">The test databases of the class (emptied for every test).</param>
    public UserSecurityTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _database = database;
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _identity = new ScriptedIdentity(_world.Master);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task The_HR_specialist_resets_the_authenticator_of_an_employee_and_it_is_audited()
    {
        var result = await As(_world.HrA).SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeA.Id));

        Assert.True(result.IsSuccess);
        Assert.Contains($"ResetAuthenticator {_world.EmployeeA.Email}", _identity.Calls);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal(AuditActions.AuthenticatorReset, entry.Action);
        Assert.Contains(_world.EmployeeA.Email!, entry.Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_authenticator_reset_is_returned_and_not_audited()
    {
        _identity.Outcome = Error.Validation("Не вдалося.");

        var result = await As(_world.HrA).SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeA.Id));

        Assert.Equal(ErrorType.Validation, result.Failure());
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Ending_all_sign_ins_needs_no_confirmation_and_leaves_the_locks()
    {
        // Review SF-3: it also forgot the wrong codes, so a stolen session gave a guesser a fresh allowance every time.
        var hr = _world.As(_world.HrA, services =>
        {
            _identity.Register(services);
            _audit.Register(services);
            services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false });
        });

        Assert.True((await hr.SendAsync(new RevokeUserSessionsCommand(_world.EmployeeA.Id))).IsSuccess);
        Assert.Equal(RequiresStepUpAttribute.ErrorCode, (await hr.SendAsync(new UnlockUserCommand(_world.EmployeeA.Id))).Error?.Code);

        Assert.Equal([$"InvalidateSessions {_world.EmployeeA.Email}"], _identity.Calls);
        Assert.Equal([AuditActions.SessionRevoked], _audit.Actions());
    }

    [Fact]
    public async Task Unlocking_an_account_keeps_its_sessions_and_is_audited()
    {
        Assert.True((await As(_world.HrA).SendAsync(new UnlockUserCommand(_world.EmployeeA.Id))).IsSuccess);

        Assert.Equal([$"Unlock {_world.EmployeeA.Email}"], _identity.Calls);
        var entry = Assert.Single(_audit.Entries);
        Assert.Equal((AuditActions.UserStatusChanged, $"Знято блокування входу {_world.EmployeeA.Email}"), entry);
    }

    [Fact]
    public async Task Security_actions_on_an_account_of_another_organization_find_nothing()
    {
        var hr = As(_world.HrA);

        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeB.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RevokeUserSessionsCommand(_world.EmployeeB.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new UnlockUserCommand(_world.EmployeeB.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new SendUserInvitationCommand(_world.EmployeeB.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await hr.SendAsync(new RevokeUserSessionsCommand(Guid.NewGuid()))).Failure());
        Assert.Empty(_identity.Calls);
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task Security_actions_on_an_account_shared_with_another_organization_are_forbidden()
    {
        var hr = As(_world.HrA);

        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new ResetUserAuthenticatorCommand(_world.Shared.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new RevokeUserSessionsCommand(_world.Shared.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new UnlockUserCommand(_world.Shared.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await hr.SendAsync(new SendUserInvitationCommand(_world.Shared.Id))).Failure());
        Assert.Empty(_identity.Calls);
    }

    [Fact]
    public async Task People_without_the_security_permission_cannot_act_on_accounts()
    {
        var employee = As(_world.EmployeeA);

        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeS.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new RevokeUserSessionsCommand(_world.EmployeeS.Id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await employee.SendAsync(new SendUserInvitationCommand(_world.EmployeeS.Id))).Failure());
        Assert.Empty(_identity.Calls);
    }

    [Fact]
    public async Task An_invitation_goes_to_an_active_account_that_awaits_activation()
    {
        var result = await As(_world.HrA).SendAsync(new SendUserInvitationCommand(_world.EmployeeA.Id));

        Assert.True(result.IsSuccess);
        var mail = Assert.Single(_world.Emails.Sent);
        Assert.Equal(_world.EmployeeA.Email, mail.To);
        Assert.Contains("https://odc.test/account/activate", mail.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invitation_ends_the_pause_of_an_account_whose_codes_were_guessed()
    {
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < 60; i++)
        {
            _world.EmployeeA.RecordActivationFailure(now, 15, 60, TimeSpan.FromMinutes(15), TimeSpan.FromHours(24));
        }

        _world.Master.SaveChanges();
        Assert.True(_world.EmployeeA.LongActivationCodes);
        Assert.Equal(60, _world.EmployeeA.ActivationFailures);

        Assert.True((await As(_world.HrA).SendAsync(new SendUserInvitationCommand(_world.EmployeeA.Id))).IsSuccess);

        _world.Master.Entry(_world.EmployeeA).Reload();
        Assert.Equal(0, _world.EmployeeA.ActivationFailures);
        Assert.False(_world.EmployeeA.LongActivationCodes);
        Assert.False(_world.EmployeeA.IsActivationPaused(now));
        Assert.Contains($"Update {_world.EmployeeA.Email}", _identity.Calls);
        Assert.Single(_world.Emails.Sent);
    }

    [Fact]
    public void Every_round_of_wrong_activation_codes_pauses_the_account_twice_as_long_up_to_a_day()
    {
        var user = new User("rounds@example.com", "Тест", "Тест", null);
        var now = DateTimeOffset.UnixEpoch;
        var pauses = new List<TimeSpan>();
        for (var i = 1; i <= 15 * 10; i++)
        {
            if (user.RecordActivationFailure(now, 15, 0, TimeSpan.FromMinutes(15), TimeSpan.FromHours(24)) == ActivationFailureOutcome.Paused)
            {
                pauses.Add(user.ActivationPausedUntil!.Value - now);
            }
        }

        Assert.Equal(
            [TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(30), TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.FromHours(4), TimeSpan.FromHours(8), TimeSpan.FromHours(16), TimeSpan.FromHours(24), TimeSpan.FromHours(24), TimeSpan.FromHours(24)],
            pauses);
        user.ResetActivationFailures();
        Assert.False(user.IsActivationPaused(now));
    }

    [Fact]
    public void After_the_ceiling_of_wrong_activation_codes_the_account_gets_long_codes_and_never_pauses_again()
    {
        // R1-T02: the pauses alone allowed a few guesses a day forever. R1-N01: a ceiling that blocked the account until
        // an administrator let anyone who knows the address lock the owner out; long codes cannot be guessed instead.
        var user = new User("ceiling@example.com", "Тест", "Тест", null);
        var now = DateTimeOffset.UnixEpoch;
        var outcomes = Enumerable.Range(1, 200).Select(_ => user.RecordActivationFailure(now, 15, 60, TimeSpan.FromMinutes(15), TimeSpan.FromHours(24))).ToList();

        Assert.Equal(3, outcomes.Count(static o => o == ActivationFailureOutcome.Paused));
        Assert.Equal(ActivationFailureOutcome.LongCodes, outcomes[59]);
        Assert.Single(outcomes, static o => o == ActivationFailureOutcome.LongCodes);
        Assert.All(outcomes.Skip(60), static o => Assert.Equal(ActivationFailureOutcome.Counted, o));
        Assert.True(user.LongActivationCodes);
        Assert.Equal(200, user.ActivationFailures);
        Assert.Null(user.ActivationPausedUntil);
        Assert.False(user.IsActivationPaused(now));

        user.ResetActivationFailures();
        Assert.False(user.LongActivationCodes);
        Assert.False(user.IsActivationPaused(now));
    }

    [Theory]
    [InlineData(11)]
    [InlineData(365)]
    public void A_long_first_pause_never_overflows(int days)
    {
        // R1-T05: a first pause over ten days overflowed the shift and turned the pause off.
        var user = new User("long@example.com", "Тест", "Тест", null);
        var now = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero);
        var first = TimeSpan.FromDays(days);
        var longest = TimeSpan.FromDays(365);
        for (var i = 1; i <= 15 * 40; i++)
        {
            if (user.RecordActivationFailure(now, 15, 0, first, longest) == ActivationFailureOutcome.Paused)
            {
                var pause = user.ActivationPausedUntil!.Value - now;
                Assert.InRange(pause, first, longest);
            }
        }

        Assert.Equal(now + longest, user.ActivationPausedUntil);
        Assert.Equal(TimeSpan.FromDays(365), Backoff.Doubling(TimeSpan.FromDays(days), int.MaxValue, TimeSpan.FromDays(365)));
        Assert.Equal(TimeSpan.MaxValue, Backoff.Doubling(TimeSpan.FromDays(days), 1000, TimeSpan.MaxValue));
        var max = new User("max@example.com", "Тест", "Тест", null);
        Assert.Equal(ActivationFailureOutcome.Paused, max.RecordActivationFailure(now, 1, 0, TimeSpan.MaxValue, TimeSpan.MaxValue));
        Assert.Equal(DateTimeOffset.MaxValue, max.ActivationPausedUntil);
    }

    [Fact]
    public async Task No_invitation_for_an_account_that_already_has_a_password_or_is_blocked()
    {
        _world.EmployeeA.PasswordHash = "hash";
        _world.EmployeeS.SetActive(false);
        _world.Master.SaveChanges();
        var hr = As(_world.HrA);

        Assert.Equal(ErrorType.Validation, (await hr.SendAsync(new SendUserInvitationCommand(_world.EmployeeA.Id))).Failure());
        Assert.Equal(ErrorType.Validation, (await hr.SendAsync(new SendUserInvitationCommand(_world.EmployeeS.Id))).Failure());
        Assert.Empty(_world.Emails.Sent);
    }

    [Fact]
    public async Task Without_e_mail_settings_an_invitation_answers_that_e_mail_is_unavailable()
    {
        var result = await _world.As(_world.HrA, static services => services.AddSingleton<IEmailOutbox>(new DisabledOutbox())).SendAsync(new SendUserInvitationCommand(_world.EmployeeA.Id));

        Assert.Equal("email_unavailable", result.Error?.Code);
        Assert.Equal(ErrorType.Unavailable, result.Error?.Type);
    }

    [Fact]
    public async Task The_export_lists_only_the_people_and_positions_of_the_administrators_organizations()
    {
        var file = (await As(_world.HrA).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv))).Ok();

        var rows = await RowsOfAsync(file);
        Assert.DoesNotContain(rows, r => r[Email] == _world.EmployeeB.Email || r[Email] == _world.HelpDeskB.Email);
        Assert.DoesNotContain(rows, static r => r[UnitCode] == "B-PROJ");
        Assert.Single(rows, r => r[Email] == _world.Shared.Email);
        Assert.Contains(rows, r => r[Email] == _world.EmployeeA.Email && r[UnitCode] == "A-HR" && r[Status] == "активний");
        Assert.Matches(@"^users-\d{8}-\d{4}\.csv$", file.FileName);
        Assert.Equal("text/csv; charset=utf-8", file.ContentType);
        Assert.Equal([AuditActions.UsersExported], _audit.Actions());
    }

    [Fact]
    public async Task The_export_follows_the_filter_and_marks_blocked_accounts()
    {
        _world.EmployeeA.SetActive(false);
        _world.Master.SaveChanges();

        var row = Assert.Single(await RowsOfAsync((await As(_world.HrA).SendAsync(new ExportUsersQuery(new UserFilterDto { Search = "employee.a" }, ReportFormat.Csv))).Ok()));

        Assert.Equal(_world.EmployeeA.Email, row[Email]);
        Assert.Equal("заблокований", row[Status]);
    }

    [Fact]
    public async Task The_workbook_names_its_filters_and_never_the_searched_text()
    {
        var filter = new UserFilterDto { Search = "employee.a", Status = UserStatusFilter.Active, UnitId = _world.AHr.Id };
        var file = (await As(_world.HrA).SendAsync(new ExportUsersQuery(filter, ReportFormat.Xlsx))).Ok();

        Assert.EndsWith(".xlsx", file.FileName, StringComparison.Ordinal);
        await using var content = file.Content;
        using var workbook = new XLWorkbook(content);
        Assert.Equal(_world.EmployeeA.Email, workbook.Worksheet(1).Cell(2, 1).GetString());
        var facts = workbook.Worksheet(2).RowsUsed().Where(static r => !r.Cell(1).IsEmpty()).ToDictionary(static r => r.Cell(1).GetString(), static r => r.Cell(2).GetString(), StringComparer.Ordinal);
        Assert.Equal(("Активні", _world.AHr.Name, "Так"), (facts["Стан"], facts["Підрозділ"], facts["Пошук"]));
        Assert.DoesNotContain(facts, static f => f.Value.Contains("employee.a", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_people_are_exported_as_a_pdf_too()
    {
        var file = (await As(_world.HrA).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Pdf))).Ok();

        Assert.Matches(@"^users-\d{8}-\d{4}\.pdf$", file.FileName);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.Equal([AuditActions.UsersExported], _audit.Actions());
        await using var content = file.Content;
        var start = new byte[5];
        await content.ReadExactlyAsync(start, TestContext.Current.CancellationToken);
        Assert.Equal("%PDF-"u8.ToArray(), start);
    }

    [Fact]
    public async Task The_export_by_a_taxpayer_number_is_a_platform_administrators()
    {
        var number = _world.EmployeeA.TaxNumber!;

        var refused = await As(_world.HrA).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv, number));
        var invalid = await As(_world.Admin).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv, "1234567890"));

        Assert.Equal(ErrorType.Forbidden, refused.Failure());
        Assert.Equal(ErrorType.Validation, invalid.Failure());
        Assert.Empty(_audit.Actions());

        var rows = await RowsOfAsync((await As(_world.Admin).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv, number))).Ok());

        Assert.NotEmpty(rows);
        Assert.All(rows, r => Assert.Equal(_world.EmployeeA.Email, r[Email]));
    }

    [Fact]
    public async Task A_cabinet_wide_export_includes_everyone()
    {
        var rows = await RowsOfAsync((await As(_world.Admin).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv))).Ok());

        Assert.Contains(rows, r => r[Email] == _world.EmployeeB.Email);
    }

    [Fact]
    public async Task Only_holders_of_the_export_permission_export()
    {
        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new ExportUsersQuery(new UserFilterDto(), ReportFormat.Csv))).Failure());
        Assert.Empty(_audit.Actions());
    }

    [Theory]
    [InlineData(SpreadsheetFormat.Xlsx, "users-import-template.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData(SpreadsheetFormat.Csv, "users-import-template.csv", "text/csv; charset=utf-8")]
    public async Task The_import_template_shows_sample_rows_in_the_chosen_format(SpreadsheetFormat format, string name, string type)
    {
        var file = (await As(_world.HrA).SendAsync(new GetUserImportTemplateQuery(format))).Ok();

        Assert.Equal(name, file.FileName);
        Assert.Equal(type, file.ContentType);
        if (format == SpreadsheetFormat.Csv)
        {
            var rows = await RowsOfAsync(file);
            Assert.Equal(3, rows.Count);
            Assert.All(rows, static r => Assert.EndsWith("@example.com", r[Email], StringComparison.Ordinal));
            return;
        }

        await using var content = file.Content;
        using var workbook = new XLWorkbook(content);
        Assert.Equal(4, workbook.Worksheet(1).LastRowUsed()?.RowNumber());
        Assert.Equal("Email", workbook.Worksheet(1).Cell(1, 1).GetString());
    }

    [Fact]
    public async Task A_password_reset_writes_its_notice_in_the_save_that_removes_the_password()
    {
        // Review R4-Q03: the notice went out after the reset was saved, in a save of its own: lost when the process died
        // in between.
        using var outbox = new RealEmailOutbox(_world.Master);

        var result = await As(_world.HrA, outbox).SendAsync(new ResetUserPasswordCommand(_world.EmployeeA.Id));

        Assert.True(result.IsSuccess);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.SecurityStamp)) && save.Notices == 1);
        Assert.Equal(_world.EmployeeA.Email, Assert.Single(outbox.Stored()).To);
    }

    [Fact]
    public async Task A_refused_reset_leaves_no_notice_and_no_entry_behind()
    {
        using var outbox = new RealEmailOutbox(_world.Master);
        _identity.Outcome = Error.Validation("Не вдалося.");

        Assert.False((await As(_world.HrA, outbox).SendAsync(new ResetUserPasswordCommand(_world.EmployeeA.Id))).IsSuccess);
        Assert.False((await As(_world.HrA, outbox).SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeA.Id))).IsSuccess);

        Assert.Equal(0, outbox.Pending());
        Assert.Empty(outbox.Stored());
        Assert.Empty(_audit.Entries);
    }

    [Fact]
    public async Task A_reset_and_an_end_of_the_sessions_are_audited_by_the_save_that_makes_them()
    {
        // Review R4-W05: the entry was a save of its own after the password was gone: a process that died in between left a
        // reset nobody made. The entry waits for the save now.
        List<string> waiting = [];
        _identity.BeforeSave = _ =>
        {
            waiting.AddRange(_audit.Actions());
            _audit.Entries.Clear();
            return Task.CompletedTask;
        };
        var hr = As(_world.HrA);

        Assert.True((await hr.SendAsync(new ResetUserPasswordCommand(_world.EmployeeA.Id))).IsSuccess);
        Assert.True((await hr.SendAsync(new ResetUserAuthenticatorCommand(_world.EmployeeA.Id))).IsSuccess);
        Assert.True((await hr.SendAsync(new RevokeUserSessionsCommand(_world.EmployeeA.Id))).IsSuccess);

        Assert.Equal([AuditActions.PasswordReset, AuditActions.AuthenticatorReset, AuditActions.SessionRevoked], waiting);
        Assert.Empty(_audit.Entries);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_owner_is_told_of_an_authenticator_reset_by_the_save_that_makes_it(bool active)
    {
        // Review R1-X02: an administrator who reset the authenticator could enrol one of their own with a known password,
        // and the owner heard of nothing.
        var person = _world.AddPerson("reset.owner@example.com", (_world.AHr, _world.Employee, true));
        person.SetActive(active);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);

        var result = await As(_world.Admin, outbox).SendAsync(new ResetUserAuthenticatorCommand(person.Id));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.SecurityStamp)) && save.Notices == 1);
        var notice = Assert.Single(outbox.Stored());
        Assert.Equal((person.Email, "Автентифікатор КОД скинуто"), (notice.To, notice.Subject));
        Assert.Equal(active, notice.Text.Contains("Відкрити кабінет", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_card_is_saved_over_a_parallel_attempt_but_not_over_another_profile()
    {
        // Review R1-X02: a check of a code that counted itself on the account while the card was saved answered 409.
        var person = _world.AddPerson("card@example.com", (_world.AHr, _world.Employee, true));
        person.EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var id = person.Id;
        _identity.BeforeSave = attempt => attempt == 1 ? ChangeElsewhereAsync(id, static _ => { }) : Task.CompletedTask;

        var moved = await As(_world.Admin, outbox).SendAsync(Card("card.moved@example.com", person.LastName));

        Assert.True(moved.IsSuccess, moved.Error?.Message);
        Assert.Equal("card@example.com", Assert.Single(outbox.Stored()).To);
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);

        // The owner changed the profile meanwhile: what the administrator saw is no longer so.
        _identity.BeforeSave = attempt => attempt == 1 ? ChangeElsewhereAsync(id, static other => other.UpdatePersonalData("Власна", "Зміна", null, null)) : Task.CompletedTask;

        var stale = await As(_world.Admin, outbox).SendAsync(Card("card.again@example.com", person.LastName));

        Assert.Equal(ErrorType.Conflict, stale.Failure());
        await using var master = new MasterDbContext(_database.MasterOptions);
        var stored = await master.Users.SingleAsync(u => u.Id == id, TestContext.Current.CancellationToken);
        Assert.Equal(("card.moved@example.com", "Власна"), (stored.Email, stored.LastName));
        Assert.Single(outbox.Stored());
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserUpdated);

        UpdateUserCommand Card(string email, string lastName)
            => new(id, new UserFormDto(email, lastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber));
    }

    [Fact]
    public async Task An_administrator_who_changes_a_confirmed_address_tells_it_in_the_save_of_the_change()
    {
        // Review R4-Q03: an administrator's change of the address told the former one nothing at all.
        var person = _world.AddPerson("confirmed@example.com", (_world.AHr, _world.Employee, true));
        person.EmailConfirmed = true;
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateUserCommand(person.Id, new UserFormDto("renamed@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber)));

        Assert.True(result.IsSuccess);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.Email)) && save.Notices == 1);
        Assert.Equal("confirmed@example.com", Assert.Single(outbox.Stored()).To);

        // Review R1-X01: the new address is unproven until its owner confirms it, on the card too.
        _world.Master.Entry(person).Reload();
        Assert.False(person.EmailConfirmed);
        Assert.False((await As(_world.Admin, outbox).SendAsync(new GetUserQuery(person.Id))).Ok().EmailConfirmed);
    }

    [Fact]
    public async Task An_address_the_owner_never_confirmed_is_told_of_its_change_without_names()
    {
        // A mistyped address of an account never activated may belong to someone else: it learns neither the person nor the
        // new address. Review R1-Y02: it learned nothing at all, so an owner whose unproven address an administrator
        // replaced never heard of it.
        var person = _world.AddPerson("typo@example.com", (_world.AHr, _world.Employee, true));
        using var outbox = new RealEmailOutbox(_world.Master);

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateUserCommand(person.Id, new UserFormDto("fixed@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber)));

        Assert.True(result.IsSuccess);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.Email)) && save.Notices == 1);
        var notice = Assert.Single(outbox.Stored());
        Assert.Equal(("typo@example.com", string.Empty), (notice.To, notice.ToName));
        foreach (var body in new[] { notice.Text, notice.Html, notice.Subject })
        {
            Assert.DoesNotContain("fixed@example.com", body, StringComparison.Ordinal);
            Assert.DoesNotContain(person.LastName, body, StringComparison.Ordinal);
            Assert.DoesNotContain(person.FirstName, body, StringComparison.Ordinal);
        }

        Assert.Contains("Адміністратор", notice.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_blocked_account_is_told_of_a_new_address_and_of_a_password_reset()
    {
        // Review R1-W03: the notices went only to active accounts, so an administrator who blocked an account, changed its
        // address, unblocked it and reset its password sent the activation to the new address while the owner heard of
        // nothing.
        var person = _world.AddPerson("blocked.owner@example.com", (_world.AHr, _world.Employee, true));
        person.EmailConfirmed = true;
        person.SetActive(false);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var admin = As(_world.Admin, outbox);

        var moved = await admin.SendAsync(new UpdateUserCommand(person.Id, new UserFormDto("taken.over@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber)));
        var reset = await admin.SendAsync(new ResetUserPasswordCommand(person.Id));

        Assert.True(moved.IsSuccess, moved.Error?.Message);
        Assert.True(reset.IsSuccess, reset.Error?.Message);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.Email)) && save.Notices == 1);
        Assert.Equal(["blocked.owner@example.com", "taken.over@example.com"], outbox.Stored().Select(static m => m.To).Order(StringComparer.Ordinal));

        // Review R1-X02: the notice of the reset calls to no activation, which sends a blocked account nothing.
        var notice = outbox.Stored().Single(static m => m.To == "taken.over@example.com");
        Assert.Contains("Обліковий запис зараз заблоковано", notice.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("/account/activate", notice.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false, "Ваш обліковий запис у КОД створено")]
    [InlineData(true, "Пароль до КОД скинуто")]
    public async Task An_unblocked_account_that_awaits_activation_is_called_to_it_by_the_save_that_unblocks_it(bool activatedBefore, string subject)
    {
        // Review R1-A01: an account reset or invited while it was blocked got no call to the activation, and unblocking it
        // told nobody, so the owner never learned that a password has to be chosen.
        var person = _world.AddPerson("waiting@example.com", (_world.AHr, _world.Employee, true));
        person.EmailConfirmed = activatedBefore;
        person.RecordActivationFailure(DateTimeOffset.UtcNow, 1, 0, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        person.SetActive(false);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);

        // The save loses its first race to a parallel check of a code: the e-mail is written once.
        _identity.BeforeSave = attempt => attempt == 1 ? ChangeElsewhereAsync(person.Id, static _ => { }) : Task.CompletedTask;
        var result = await As(_world.Admin, outbox).SendAsync(new SetUserStatusCommand(person.Id, true));

        Assert.True(result.IsSuccess, result.Error?.Message);
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.IsActive)) && save.Notices == 1);
        var call = Assert.Single(outbox.Stored());
        Assert.Equal((person.Email, subject), (call.To, call.Subject));
        Assert.Contains("/account/activate", call.Html, StringComparison.Ordinal);
        Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserStatusChanged);
        await _world.Master.Entry(person).ReloadAsync(TestContext.Current.CancellationToken);
        Assert.Equal((true, 0, false), (person.IsActive, person.ActivationFailures, person.LongActivationCodes));

        // Unblocked already: no second call.
        _identity.BeforeSave = null;
        Assert.True((await As(_world.Admin, outbox).SendAsync(new SetUserStatusCommand(person.Id, true))).IsSuccess);
        Assert.Single(outbox.Stored());
    }

    [Fact]
    public async Task Blocking_an_account_unblocking_one_with_a_password_and_a_refused_unblocking_call_nobody()
    {
        var waiting = _world.AddPerson("still.waiting@example.com", (_world.AHr, _world.Employee, true));
        var owner = _world.AddPerson("with.password@example.com", (_world.AHr, _world.Employee, true));
        owner.PasswordHash = "hash";
        owner.SetActive(false);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var admin = As(_world.Admin, outbox);

        Assert.True((await admin.SendAsync(new SetUserStatusCommand(owner.Id, true))).IsSuccess);
        Assert.True((await admin.SendAsync(new SetUserStatusCommand(waiting.Id, false))).IsSuccess);
        Assert.Empty(outbox.Stored());

        // Review SF-9: one save blocks the account and ends its sign-ins.
        Assert.Contains($"UpdateAndEndSessions {waiting.Email}", _identity.Calls);
        Assert.DoesNotContain($"InvalidateSessions {waiting.Email}", _identity.Calls);

        _identity.Outcome = Error.Validation("Не вдалося.");
        Assert.False((await admin.SendAsync(new SetUserStatusCommand(waiting.Id, true))).IsSuccess);
        Assert.Equal(0, outbox.Pending());
        Assert.Empty(outbox.Stored());
    }

    [Fact]
    public async Task An_administrator_who_changes_the_address_closes_its_activation_requests()
    {
        // Review R1-W01: a code e-mailed to the former address still opened the account after an administrator moved it to
        // another address. Every request of the former address and of the account is closed in the save of the change.
        var person = _world.AddPerson("former.address@example.com", (_world.AHr, _world.Employee, true));
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var now = DateTimeOffset.UtcNow;
        var formerHash = AccountActivationService.HashEmail("FORMER.ADDRESS@EXAMPLE.COM");
        var other = new ActivationChallenge(AccountActivationService.HashEmail("SOMEONE.ELSE@EXAMPLE.COM"), null, [1], now, now.AddMinutes(10));
        _world.Master.Set<ActivationChallenge>().AddRange(
            new ActivationChallenge(formerHash, person.Id, [1], now, now.AddMinutes(10)),
            new ActivationChallenge(formerHash, null, [1], now, now.AddMinutes(10), forOtherBrowser: true),
            other);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);

        var result = await As(_world.Admin, outbox).SendAsync(new UpdateUserCommand(person.Id, new UserFormDto("current.address@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber)));

        Assert.True(result.IsSuccess, result.Error?.Message);
        var requests = await _world.Master.Set<ActivationChallenge>().AsNoTracking().ToListAsync(TestContext.Current.CancellationToken);
        Assert.All(requests.Where(r => r.EmailHash == formerHash), static r => Assert.NotNull(r.CodeEndedAt));
        Assert.Null(requests.Single(r => r.Id == other.Id).CodeEndedAt);
        Assert.Equal(3, requests.Count);

        // A change of nothing but the case closes nothing.
        var again = new ActivationChallenge(AccountActivationService.HashEmail("CURRENT.ADDRESS@EXAMPLE.COM"), person.Id, [1], now, now.AddMinutes(10));
        _world.Master.Set<ActivationChallenge>().Add(again);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        var recased = await As(_world.Admin, outbox).SendAsync(new UpdateUserCommand(person.Id, new UserFormDto("Current.Address@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber)));
        Assert.True(recased.IsSuccess, recased.Error?.Message);
        Assert.Null((await _world.Master.Set<ActivationChallenge>().AsNoTracking().SingleAsync(r => r.Id == again.Id, TestContext.Current.CancellationToken)).CodeEndedAt);
    }

    [Fact]
    public async Task Ones_own_password_authenticator_and_address_are_not_changed_on_the_card()
    {
        // Audit AUTH-01: whoever sat down at an administrator's open session moved the administrator's own address and reset
        // their authenticator without a single code. The profile asks for one.
        var admin = As(_world.Admin);
        var own = _world.Admin;

        Result[] refused =
        [
            await admin.SendAsync(new ResetUserPasswordCommand(own.Id)),
            await admin.SendAsync(new ResetUserAuthenticatorCommand(own.Id)),
            await admin.SendAsync(Card("moved.admin@example.com")),
        ];

        Assert.All(refused, static r => Assert.Equal("own_account", r.Error?.Code));
        Assert.Empty(_identity.Calls);
        Assert.Empty(_world.Emails.Sent);
        Assert.Empty(_audit.Entries);

        // Everything else of one's own card stays an administrator's.
        var saved = await admin.SendAsync(Card(own.Email!));
        Assert.True(saved.IsSuccess, saved.Error?.Message);

        UpdateUserCommand Card(string email)
            => new(own.Id, new UserFormDto(email, own.LastName, own.FirstName, own.MiddleName, own.PhoneNumber, [new PositionInputDto(_world.A.Id, _world.Administrator.Id, null, true)], [], [], own.TaxNumber));
    }

    [Fact]
    public async Task Nothing_of_another_account_changes_without_a_fresh_confirmation()
    {
        // Audit AUTH-01: the pipeline asks before the handler reads anything; a platform administrator too, who keeps every
        // right and only confirms that it is them.
        var admin = _world.As(_world.Admin, services =>
        {
            _identity.Register(services);
            _audit.Register(services);
            services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false });
        });
        var person = _world.EmployeeA;
        var card = new UserFormDto("stolen@example.com", person.LastName, person.FirstName, person.MiddleName, person.PhoneNumber, [new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true)], [], [], person.TaxNumber);

        Result[] refused =
        [
            await admin.SendAsync(new ResetUserPasswordCommand(person.Id)),
            await admin.SendAsync(new ResetUserAuthenticatorCommand(person.Id)),
            await admin.SendAsync(new SetUserStatusCommand(person.Id, false)),
            await admin.SendAsync(new UpdateUserCommand(person.Id, card)),
        ];

        Assert.All(refused, static r => Assert.Equal("step_up_required", r.Error?.Code));
        Assert.Empty(_identity.Calls);
        Assert.Empty(_audit.Entries);

        // What only protects an account needs none; who holds no permission is told of that, never asked for a code.
        Assert.True((await admin.SendAsync(new RevokeUserSessionsCommand(person.Id))).IsSuccess);
        var employee = _world.As(person, static services => services.AddSingleton<IStepUp>(new ScriptedStepUp { Confirmed = false }));
        var stranger = await employee.SendAsync(new ResetUserPasswordCommand(_world.HrA.Id));
        Assert.Equal(ErrorType.Forbidden, stranger.Failure());
        Assert.NotEqual("step_up_required", stranger.Error?.Code);
    }

    [Fact]
    public async Task Only_holders_of_the_import_permission_get_the_template()
    {
        Assert.Equal(ErrorType.Forbidden, (await As(_world.EmployeeA).SendAsync(new GetUserImportTemplateQuery(SpreadsheetFormat.Csv))).Failure());
    }

    /// <summary>
    /// Reads the rows of an exported CSV file: every field stands in quotes, and none of these holds a quote or a line break.
    /// </summary>
    /// <param name="file">The file.</param>
    /// <returns>The fields of every row but the headings.</returns>
    private static async Task<IReadOnlyList<string[]>> RowsOfAsync(DownloadableFile file)
    {
        await using var content = file.Content;
        using var reader = new StreamReader(content, Encoding.UTF8);
        var lines = (await reader.ReadToEndAsync(TestContext.Current.CancellationToken)).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        return [.. lines.Skip(1).Select(static line => line[1..^1].Split("\";\""))];
    }

    /// <summary>
    /// Changes an account in a request of its own, with a new concurrency stamp.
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
    /// An outbox without e-mail settings.
    /// </summary>
    private sealed class DisabledOutbox : IEmailOutbox
    {
        /// <inheritdoc />
        public bool IsEnabled => false;

        /// <inheritdoc />
        public void Enqueue(EmailMessage message) => throw new InvalidOperationException("E-mail is off.");

        /// <inheritdoc />
        public void Discard()
        {
        }

        /// <inheritdoc />
        public Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken) => throw new InvalidOperationException("E-mail is off.");
    }
}
