using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Infrastructure.Spreadsheets;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Realtime;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// Importing people from a spreadsheet: the file, the rows it refuses with their reasons, and what applying it changes.
/// </summary>
public sealed class UserImportTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B; HrA imports the people of A.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserImportTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public UserImportTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_file_too_large_of_another_type_damaged_or_empty_is_refused()
    {
        var hr = _world.As(_world.HrA);

        var large = await hr.SendAsync(new ImportUsersCommand(new FileUpload(Stream.Null, "users.xlsx", "application/octet-stream", ImportUsersHandler.MaxImportSize + 1), DryRun: true));
        var text = await hr.SendAsync(new ImportUsersCommand(File("users.txt"), DryRun: true));
        var empty = await hr.SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: true));
        _world.SheetError = new InvalidDataException("Файл пошкоджено.");
        var damaged = await hr.SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: true));

        Assert.Equal("Файл імпорту не може бути більшим за 5 МБ.", large.Error?.Message);
        Assert.Equal("Підтримуються файли .xlsx та .csv.", text.Error?.Message);
        Assert.Equal("Файл не містить жодного рядка з даними.", empty.Error?.Message);
        Assert.Equal("Файл пошкоджено.", damaged.Error?.Message);
    }

    [Fact]
    public async Task An_import_that_gets_no_turn_to_be_read_is_put_off()
    {
        // A lane whose only place is taken for good.
        using var lane = new SpreadsheetLane(1, TimeSpan.Zero);
        using var release = new ManualResetEventSlim();
        using var taken = new ManualResetEventSlim();
        var cancellationToken = TestContext.Current.CancellationToken;
        var holding = Task.Run(
            () => lane.RunAsync(
                () =>
                {
                    taken.Set();
                    release.Wait(cancellationToken);
                    return "held";
                },
                cancellationToken),
            cancellationToken);
        taken.Wait(cancellationToken);
        _world.SheetRows = [Row(2, "new@example.com", "A-HR")];

        var result = await _world.As(_world.HrA, services => services.AddSingleton(lane)).SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: true));
        release.Set();
        await holding;

        Assert.Equal(("import_busy", ErrorType.Unavailable), (result.Error?.Code, result.Error?.Type));
    }

    [Fact]
    public async Task Every_refused_row_is_named_with_its_reason_and_nothing_is_applied()
    {
        _world.SheetRows =
        [
            Row(2, "not an address", "A-HR"),
            Row(3, "no.name@example.com", "A-HR") with { FirstName = " " },
            Row(4, "unit@example.com", "NOWHERE"),
            Row(5, "role@example.com", "A-HR") with { RoleCode = "nobody" },
            Row(6, "steward@example.com", "A-HR") with { RoleCode = _world.Steward.Code },
            Row(7, "no.position@example.com", null),
            Row(8, _world.HrA.Email!, "A-HR") with { Status = "Заблокований" },
            Row(9, _world.StewardA.Email!, "A-HR"),
            Row(10, "fine@example.com", "A-HR"),
        ];

        var report = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: false))).Ok();

        Assert.False(report.Applied);
        Assert.Equal((9, 5, 2), (report.TotalRows, report.UsersToCreate, report.UsersToUpdate));
        Assert.Equal(
            [
                (2, "Некоректна електронна пошта."),
                (3, "Прізвище та ім'я є обов'язковими."),
                (4, "Підрозділ із кодом «NOWHERE» не знайдено."),
                (5, "Роль із кодом «nobody» не знайдено."),
                (6, $"Ви не можете призначати роль «{_world.Steward.Name}»."),
                (7, "Вкажіть код підрозділу й код ролі: обліковий запис без посад бачить лише адміністратор усіх організацій."),
                (8, "Обліковий запис із цією поштою вже існує й має посади в організаціях, якими Ви не керуєте, тому імпорт не може його змінювати."),
                (9, "Цей обліковий запис має більше прав, ніж Ви, тому імпорт не може його змінювати."),
            ],
            report.Errors.Select(static e => (e.Row, e.Message)));
        Assert.DoesNotContain(_world.Master.Users, u => u.Email == "fine@example.com");

        // Nobody blocks their own account, not even an administrator of every organization.
        _world.SheetRows = [Row(2, _world.Admin.Email!, "A") with { RoleCode = _world.Administrator.Code, Status = "ні" }];
        var own = (await _world.As(_world.Admin).SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: false))).Ok();
        var refused = Assert.Single(own.Errors);
        Assert.Equal((2, "Ви не можете заблокувати власний обліковий запис."), (refused.Row, refused.Message));

        // Nor does the import replace the importer's own positions.
        _world.SheetRows = [Row(2, _world.Admin.Email!, "A") with { RoleCode = _world.Administrator.Code }];
        var positions = _world.Db.StaffPositions.AsNoTracking().Count(p => p.UserId == _world.Admin.Id);
        var mine = (await _world.As(_world.Admin).SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: false))).Ok();
        Assert.Equal((2, "Імпорт не змінює Ваш власний обліковий запис: змініть його посади в редакторі користувача."), (Assert.Single(mine.Errors).Row, Assert.Single(mine.Errors).Message));
        Assert.Equal(positions, _world.Db.StaffPositions.AsNoTracking().Count(p => p.UserId == _world.Admin.Id));
    }

    [Fact]
    public async Task Rows_of_one_address_make_one_account_with_every_position_and_a_blocked_one_loses_its_sessions()
    {
        var stamp = _world.EmployeeA.SecurityStamp;
        _world.SheetRows =
        [
            Row(2, "Two.Places@example.com", "A-HR") with { PositionTitle = "Інспектор" },
            Row(3, "two.places@example.com", "S-DEV"),
            Row(4, _world.EmployeeA.Email!, "A-HR") with { Status = "blocked", PhoneNumber = "+380501112233" },
        ];

        var report = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false))).Ok();

        Assert.True(report.Applied);
        Assert.Equal((1, 1), (report.UsersToCreate, report.UsersToUpdate));
        var created = _world.Master.Users.AsNoTracking().Single(u => u.Email == "two.places@example.com");
        Assert.True(created.IsActive);
        Assert.Equal(
            [(_world.AHr.Id, true, (string?)"Інспектор"), (_world.SDev.Id, false, null)],
            _world.Db.StaffPositions.AsNoTracking().Where(p => p.UserId == created.Id).OrderByDescending(static p => p.IsPrimary).AsEnumerable().Select(static p => (p.OrganizationUnitId, p.IsPrimary, p.Title)).ToList());
        var blocked = _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeA.Id);
        Assert.Equal((false, "+380501112233"), (blocked.IsActive, blocked.PhoneNumber));

        // A new security stamp ends every sign-in made under the former one.
        Assert.NotNull(blocked.SecurityStamp);
        Assert.NotEqual(stamp, blocked.SecurityStamp);
    }

    [Fact]
    public async Task The_live_connections_of_a_blocked_account_close_only_once_the_import_is_committed()
    {
        // Review R1-C05: they closed inside the transaction, so an import that failed at a later row had closed them too.
        var live = new ClosedConnections(() => _world.Master.Database.CurrentTransaction is null);
        var blocked = Row(2, _world.EmployeeA.Email!, "A-HR") with { Status = "blocked" };
        _world.SheetRows = [blocked, Row(3, "long.phone@example.com", "A-HR") with { PhoneNumber = new string('1', 40) }];

        var failed = await _world.As(_world.HrA, services => services.AddSingleton<ILiveSignIns>(live)).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false));

        Assert.Equal(ErrorType.Validation, failed.Failure());
        Assert.Empty(live.Closed);
        Assert.True((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == _world.EmployeeA.Id, TestContext.Current.CancellationToken)).IsActive);

        _world.Master.ChangeTracker.Clear();
        _world.SheetRows = [blocked, Row(3, _world.EmployeeS.Email!, "S-DEV")];
        Assert.True((await _world.As(_world.HrA, services => services.AddSingleton<ILiveSignIns>(live)).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false))).Ok().Applied);

        Assert.Equal([(_world.EmployeeA.Id, true)], live.Closed);
    }

    [Fact]
    public async Task An_account_the_import_unblocks_while_it_awaits_activation_is_called_to_it_by_its_save()
    {
        // Review R1-A01: the import unblocked it and invited only the accounts it created.
        var waiting = _world.AddPerson("waiting@example.com", (_world.AHr, _world.Employee, true));
        var owner = _world.AddPerson("with.password@example.com", (_world.AHr, _world.Employee, true));
        owner.PasswordHash = "hash";
        waiting.SetActive(false);
        owner.SetActive(false);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        using var outbox = new RealEmailOutbox(_world.Master);
        var identity = new ScriptedIdentity(_world.Master);
        _world.SheetRows = [Row(2, waiting.Email!, "A-HR"), Row(3, owner.Email!, "A-HR"), Row(4, "created@example.com", "A-HR"), Row(5, _world.EmployeeA.Email!, "A-HR")];

        // Refused: nobody is told of anything.
        identity.Outcome = Error.Validation("Не вдалося.");
        Assert.False((await Import()).IsSuccess);
        Assert.Equal(0, outbox.Pending());
        Assert.Empty(outbox.Stored());

        identity.Outcome = Result.Success();
        _world.Master.ChangeTracker.Clear();
        var report = (await Import()).Ok();

        Assert.True(report.Applied);

        // Review R1-B03: the invitation of the account it created and the call to the one it unblocked are counted apart;
        // the unblocked account that has a password is called to nothing.
        Assert.Equal((1, 1, true), (report.InvitationsSent, report.ActivationCalls, report.EmailConfigured));
        Assert.Contains(outbox.Saves, static save => save.Changed.Contains(nameof(User.IsActive)) && save.Notices == 1);
        Assert.Equal(["created@example.com", "waiting@example.com"], outbox.Stored().Select(static m => m.To).Order(StringComparer.Ordinal));
        Assert.All(_world.Master.Users.AsNoTracking().Where(u => u.Id == waiting.Id || u.Id == owner.Id), static u => Assert.True(u.IsActive));

        Task<Result<UserImportReportDto>> Import() => _world.As(_world.HrA, services =>
        {
            identity.Register(services);
            outbox.Register(services);
        }).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false));
    }

    [Fact]
    public async Task An_import_that_only_unblocks_people_reports_them_apart_from_new_accounts_with_and_without_email()
    {
        // Review R1-B03: such an import said "new accounts: 0, invitations sent: 2", and nothing at all without e-mail.
        var first = _world.AddPerson("first.waiting@example.com", (_world.AHr, _world.Employee, true));
        var second = _world.AddPerson("second.waiting@example.com", (_world.AHr, _world.Employee, true));
        var owner = _world.AddPerson("has.password@example.com", (_world.AHr, _world.Employee, true));
        owner.PasswordHash = "hash";
        foreach (var user in new[] { first, second, owner })
        {
            user.SetActive(false);
        }

        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        _world.SheetRows = [Row(2, first.Email!, "A-HR"), Row(3, second.Email!, "A-HR"), Row(4, owner.Email!, "A-HR")];

        // A trial run unblocks nobody and says whether the cabinet sends e-mail.
        var silent = new SilentOutbox();
        var trial = (await Import(silent, dryRun: true)).Ok();
        Assert.Equal((false, 0, 0, false), (trial.Applied, trial.InvitationsSent, trial.ActivationCalls, trial.EmailConfigured));

        // Without e-mail: nobody is written to, and the report still counts whom the administrator has to tell.
        var quiet = (await Import(silent, dryRun: false)).Ok();
        Assert.Equal((true, 0, 0, 2, false), (quiet.Applied, quiet.UsersToCreate, quiet.InvitationsSent, quiet.ActivationCalls, quiet.EmailConfigured));
        Assert.Empty(silent.Messages);
        Assert.All(_world.Master.Users.AsNoTracking().Where(u => u.Id == first.Id || u.Id == second.Id || u.Id == owner.Id), static u => Assert.True(u.IsActive));

        // With e-mail: the same people blocked and imported again are called, and none of them is an invitation of a new
        // account.
        _world.Master.ChangeTracker.Clear();
        foreach (var user in await _world.Master.Users.Where(u => u.Id == first.Id || u.Id == second.Id || u.Id == owner.Id).ToListAsync(TestContext.Current.CancellationToken))
        {
            user.SetActive(false);
        }

        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);
        _world.Master.ChangeTracker.Clear();
        var told = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false))).Ok();
        Assert.Equal((true, 0, 0, 2, true), (told.Applied, told.UsersToCreate, told.InvitationsSent, told.ActivationCalls, told.EmailConfigured));
        Assert.Equal([first.Email!, second.Email!], _world.Emails.Sent.Select(static m => m.To).Order(StringComparer.Ordinal));

        Task<Result<UserImportReportDto>> Import(SilentOutbox outbox, bool dryRun)
            => _world.As(_world.HrA, services => services.AddSingleton<IEmailOutbox>(outbox)).SendAsync(new ImportUsersCommand(File("users.csv"), dryRun));
    }

    [Fact]
    public async Task The_taxpayer_number_is_imported_once_per_person_and_an_empty_cell_keeps_the_stored_one()
    {
        var kept = _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeS.Id).TaxNumber;
        var taken = _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeA.Id).TaxNumber!;
        var elsewhere = _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeB.Id).TaxNumber!;

        // Refused: a malformed number, a wrong check digit, two numbers for one person, one number for two people, the
        // number of an account the file does not name. The number of an account of another organization tells nothing
        // (review R2-Q01): the administrator may not learn whose it is, and its owner's signature binds it.
        _world.SheetRows =
        [
            Row(2, "short@example.com", "A-HR") with { TaxNumber = "12345" },
            Row(3, "digit@example.com", "A-HR") with { TaxNumber = "1234567890" },
            Row(4, "twice@example.com", "A-HR") with { TaxNumber = "1234567899" },
            Row(5, "twice@example.com", "S-DEV") with { TaxNumber = "3000011113" },
            Row(6, "first@example.com", "A-HR") with { TaxNumber = "3000022229" },
            Row(7, "second@example.com", "A-HR") with { TaxNumber = "3000022229" },
            Row(8, "other@example.com", "A-HR") with { TaxNumber = taken },
            Row(9, "unseen@example.com", "A-HR") with { TaxNumber = elsewhere },
        ];
        var refused = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: true))).Ok();
        Assert.Equal([2, 3, 4, 7, 8], refused.Errors.Select(static e => e.Row));
        Assert.Contains("10 цифр", refused.Errors[0].Message, StringComparison.Ordinal);
        Assert.Contains("контрольна цифра", refused.Errors[1].Message, StringComparison.Ordinal);
        Assert.Contains("різні РНОКПП", refused.Errors[2].Message, StringComparison.Ordinal);
        Assert.Contains("іншому рядку", refused.Errors[3].Message, StringComparison.Ordinal);
        Assert.Contains("іншої людини", refused.Errors[4].Message, StringComparison.Ordinal);

        // Applied: a new account gets its number, an existing one a new number, and an empty cell keeps the stored one.
        var identity = new ScriptedIdentity(_world.Master);
        _world.SheetRows =
        [
            Row(2, "new@example.com", "A-HR") with { TaxNumber = " 3000033334 " },
            Row(3, _world.EmployeeA.Email!, "A-HR") with { TaxNumber = "3000044440" },
            Row(4, _world.EmployeeS.Email!, "S-DEV"),
        ];
        Assert.True((await _world.As(_world.HrA, identity.Register).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false))).Ok().Applied);
        var numbers = _world.Master.Users.AsNoTracking().ToDictionary(static u => u.Email!, static u => u.TaxNumber);
        Assert.Equal("3000033334", numbers["new@example.com"]);
        Assert.Equal("3000044440", numbers[_world.EmployeeA.Email!]);
        Assert.Equal(kept, numbers[_world.EmployeeS.Email!]);
    }

    [Fact]
    public async Task A_row_that_repeats_the_number_its_account_holds_is_not_checked_again()
    {
        // Review R2-V03: two accounts carry one number (entered before, by administrators who could not see each other);
        // re-importing one of them with the number it has changes nothing and is no conflict, a new number still is.
        var twin = _world.Master.Users.Single(u => u.Id == _world.EmployeeA.Id);
        twin.SetTaxNumber(_world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeS.Id).TaxNumber);
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        _world.SheetRows =
        [
            Row(2, _world.EmployeeA.Email!, "A-HR") with { TaxNumber = twin.TaxNumber },
            Row(3, "fresh@example.com", "A-HR") with { TaxNumber = twin.TaxNumber },
        ];
        var result = (await _world.As(_world.HrA).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: true))).Ok();

        Assert.Equal([3], result.Errors.Select(static e => e.Row));
    }

    [Fact]
    public async Task An_account_the_identity_store_refuses_stops_the_whole_import()
    {
        var identity = new ScriptedIdentity(_world.Master) { Outcome = Error.Validation("Пошта вже зайнята.") };
        _world.SheetRows = [Row(2, "refused@example.com", "A-HR")];

        var result = await _world.As(_world.HrA, identity.Register).SendAsync(new ImportUsersCommand(File("users.xlsx"), DryRun: false));

        Assert.Equal("refused@example.com: Пошта вже зайнята.", result.Error?.Message);
        Assert.DoesNotContain(_world.Master.Users, u => u.Email == "refused@example.com");
    }

    [Fact]
    public async Task Accounts_an_import_created_are_taken_back_when_their_positions_cannot_be_written()
    {
        // The organization's database refuses every new position (a trigger of this test, dropped at its end).
        const string Refuse = """
            CREATE OR REPLACE FUNCTION import_test_refuse() RETURNS trigger LANGUAGE plpgsql AS $fn$ BEGIN RAISE EXCEPTION 'positions refused'; END $fn$;
            DROP TRIGGER IF EXISTS import_test_refuse ON staff_positions;
            CREATE TRIGGER import_test_refuse BEFORE INSERT ON staff_positions FOR EACH ROW EXECUTE FUNCTION import_test_refuse();
            """;
        const string Allow = "DROP TRIGGER IF EXISTS import_test_refuse ON staff_positions; DROP FUNCTION IF EXISTS import_test_refuse();";
        var identity = new ScriptedIdentity(_world.Master);
        _world.SheetRows = [Row(2, "new.person@example.com", "A-HR"), Row(3, _world.EmployeeA.Email!, "A-HR") with { PhoneNumber = "+380501112233" }];
        await _world.Db.Database.ExecuteSqlRawAsync(Refuse, TestContext.Current.CancellationToken);
        try
        {
            await Assert.ThrowsAnyAsync<DbUpdateException>(() => _world.As(_world.HrA, identity.Register).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false)));
        }
        finally
        {
            await _world.Db.Database.ExecuteSqlRawAsync(Allow, TestContext.Current.CancellationToken);
        }

        // The new account is gone (an administrator of A could not reach it without a position); the existing one keeps
        // its new data, and the same file imported again completes it.
        Assert.DoesNotContain(_world.Master.Users.AsNoTracking(), u => u.Email == "new.person@example.com");
        Assert.Equal("+380501112233", _world.Master.Users.AsNoTracking().Single(u => u.Id == _world.EmployeeA.Id).PhoneNumber);
        var again = (await _world.As(_world.HrA, identity.Register).SendAsync(new ImportUsersCommand(File("users.csv"), DryRun: false))).Ok();
        Assert.Equal((1, 1), (again.UsersToCreate, again.UsersToUpdate));
        var created = _world.Master.Users.AsNoTracking().Single(u => u.Email == "new.person@example.com");
        Assert.True(_world.Db.StaffPositions.AsNoTracking().Any(p => p.UserId == created.Id && p.OrganizationUnitId == _world.AHr.Id));
    }

    /// <summary>
    /// Builds an import file; its rows come from the fake spreadsheet.
    /// </summary>
    /// <param name="name">The file name.</param>
    /// <returns>The file.</returns>
    private static FileUpload File(string name) => new(Stream.Null, name, "application/octet-stream", 1);

    /// <summary>
    /// Builds an import row of an employee.
    /// </summary>
    /// <param name="row">The row number.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="unitCode">The unit (null: no position).</param>
    /// <returns>The row.</returns>
    private UserSheetRow Row(int row, string email, string? unitCode)
        => new(row, email, "Імпорт", "Тест", null, null, unitCode, unitCode is null ? null : _world.Employee.Code, null, null);

    /// <summary>
    /// Records whose live connections were closed, and whether the change was committed by then.
    /// </summary>
    /// <param name="committed">Whether no transaction is open.</param>
    private sealed class ClosedConnections(Func<bool> committed) : ILiveSignIns
    {
        /// <summary>
        /// Gets the accounts whose connections were closed.
        /// </summary>
        public List<(Guid UserId, bool Committed)> Closed { get; } = [];

        /// <inheritdoc />
        public void Close(Guid signInId) => throw new NotSupportedException("The import ends whole accounts' sign-ins.");

        /// <inheritdoc />
        public void CloseAll(Guid userId, Guid? exceptSignInId) => Closed.Add((userId, committed()));
    }

    /// <summary>
    /// The outbox of a cabinet without configured e-mail; keeps what it is given all the same, so a test sees that nothing was.
    /// </summary>
    private sealed class SilentOutbox : IEmailOutbox
    {
        /// <summary>
        /// Gets the e-mails somebody tried to send.
        /// </summary>
        public List<EmailMessage> Messages { get; } = [];

        /// <inheritdoc />
        public bool IsEnabled => false;

        /// <inheritdoc />
        public void Enqueue(EmailMessage message) => Messages.Add(message);

        /// <inheritdoc />
        public void Discard()
        {
            // What was tried stays recorded.
        }

        /// <inheritdoc />
        public Task SendAsync(IReadOnlyCollection<EmailMessage> messages, CancellationToken cancellationToken)
        {
            Messages.AddRange(messages);
            return Task.CompletedTask;
        }
    }
}
