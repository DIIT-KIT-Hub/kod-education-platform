using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Options;
using ODC.Modules.People.Users.Services;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// What an organization's administrator learns of an address an account of another organization has (audit finding TEN-05):
/// that it cannot be used, nothing more; every such answer is in the platform's trail and a day has a limited number of
/// them, on the card and in an import alike.
/// </summary>
public sealed class ForeignAddressTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// What was audited.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ForeignAddressTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public ForeignAddressTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets a position in the HR division of A.
    /// </summary>
    private PositionInputDto Position => new(_world.AHr.Id, _world.Employee.Id, null, true);

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task An_address_of_another_organization_only_cannot_be_used_and_one_of_their_own_people_exists()
    {
        var hr = Hr();
        var elsewhere = _world.EmployeeB.Email!;

        var created = await hr.SendAsync(new CreateUserCommand(New(elsewhere)));
        var changed = await hr.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Card(elsewhere.ToUpperInvariant())));
        var own = await hr.SendAsync(new CreateUserCommand(New(_world.EmployeeS.Email!)));

        Assert.Equal((ErrorType.Conflict, UserDirectory.AddressUnavailableCode), (created.Failure(), created.Error?.Code));
        Assert.Equal((ErrorType.Conflict, UserDirectory.AddressUnavailableCode), (changed.Failure(), changed.Error?.Code));
        Assert.DoesNotContain("існує", created.Error!.Message, StringComparison.Ordinal);
        Assert.Equal("Користувач із такою електронною поштою вже існує.", own.Error?.Message);

        // The platform's trail says who asked and how often, never for whom.
        var entries = _audit.Entries.FindAll(static e => e.Action == AuditActions.UserAddressesRefused);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.DoesNotContain("@", e.Details, StringComparison.Ordinal));

        // A platform administrator sees every account and is told whose it is not.
        Assert.Equal("Користувач із такою електронною поштою вже існує.", (await _world.As(_world.Admin).SendAsync(new CreateUserCommand(New(elsewhere)))).Error?.Message);
    }

    [Fact]
    public async Task A_form_refused_for_anything_else_tells_nothing_about_its_address()
    {
        var hr = Hr();
        PositionInputDto foreign = new(_world.BProj.Id, _world.Employee.Id, null, true);

        var taken = await hr.SendAsync(new CreateUserCommand(New(_world.EmployeeB.Email!) with { Positions = [foreign] }));
        var free = await hr.SendAsync(new CreateUserCommand(New("free@example.com") with { Positions = [foreign] }));

        Assert.Equal(free.Error, taken.Error);
        Assert.Empty(_audit.Entries);

        // Nor does saving a card with its own address count.
        Assert.True((await hr.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Card(_world.EmployeeA.Email!)))).IsSuccess);
        Assert.DoesNotContain(AuditActions.UserAddressesRefused, _audit.Actions());
    }

    [Fact]
    public async Task After_the_days_refusals_a_free_and_a_taken_address_answer_alike()
    {
        var hr = Hr(limit: 2);
        for (var refusal = 0; refusal < 2; refusal++)
        {
            Assert.Equal(UserDirectory.AddressUnavailableCode, (await hr.SendAsync(new CreateUserCommand(New(_world.EmployeeB.Email!)))).Error?.Code);
        }

        var taken = await hr.SendAsync(new CreateUserCommand(New(_world.EmployeeB.Email!)));
        var free = await hr.SendAsync(new CreateUserCommand(New("free@example.com")));
        _world.SheetRows = [Row(2, "free@example.com", "A-HR")];
        var import = await hr.SendAsync(new ImportUsersCommand(File(), DryRun: true));

        Assert.Equal((ErrorType.TooManyRequests, UserDirectory.TooManyAddressesCode), (taken.Failure(), taken.Error?.Code));
        Assert.Equal(taken.Error, free.Error);
        Assert.Equal(taken.Error, import.Error);

        // Work with the people one has goes on, and another administrator has limits of their own.
        Assert.True((await hr.SendAsync(new UpdateUserCommand(_world.EmployeeA.Id, Card(_world.EmployeeA.Email!)))).IsSuccess);
        Assert.True((await _world.As(_world.Admin).SendAsync(new CreateUserCommand(New("free@example.com")))).IsSuccess);
    }

    [Fact]
    public async Task An_import_and_its_trial_answer_no_more_than_the_card_and_count_every_address()
    {
        var token = TestContext.Current.CancellationToken;
        var nobody = _world.AddPerson("no.position@example.com");
        _world.SheetRows =
        [
            Row(2, _world.EmployeeB.Email!, "A-HR"),
            Row(3, nobody.Email!, "A-HR"),
            Row(4, _world.EmployeeB.Email!.Replace("employee", "help", StringComparison.Ordinal), null),
            Row(5, "unknown@example.com", null),
            Row(6, _world.Shared.Email!, "A-HR"),
            Row(7, "free@example.com", "A-HR"),
        ];

        var trial = (await Hr(limit: 5).SendAsync(new ImportUsersCommand(File(), DryRun: true))).Ok();

        // An account of B and one without a position anywhere answer alike; without a position in the file an account
        // answers as an unknown address does; a person who works here too is known here anyway.
        var messages = trial.Errors.ToDictionary(static e => e.Row, static e => e.Message);
        Assert.StartsWith("Цю адресу не можна використати.", messages[2], StringComparison.Ordinal);
        Assert.Equal(messages[2], messages[3]);
        Assert.Equal(messages[5], messages[4]);
        Assert.StartsWith("Обліковий запис із цією поштою вже існує", messages[6], StringComparison.Ordinal);
        Assert.False(messages.ContainsKey(7));
        Assert.Equal((5, 1), (trial.UsersToCreate, trial.UsersToUpdate));
        Assert.Contains("— 2", Assert.Single(_audit.Entries, static e => e.Action == AuditActions.UserAddressesRefused).Details, StringComparison.Ordinal);

        // Two more fit in the day, the next two do not: nothing of the file is answered.
        Assert.True((await Hr(limit: 5).SendAsync(new ImportUsersCommand(File(), DryRun: true))).IsSuccess);
        var spent = await Hr(limit: 5).SendAsync(new ImportUsersCommand(File(), DryRun: true));
        Assert.Equal(UserDirectory.TooManyAddressesCode, spent.Error?.Code);
        Assert.False(await _world.Master.Users.AnyAsync(static u => u.Email == "free@example.com", token));
    }

    /// <summary>
    /// The file of an import; its rows come from the fake spreadsheet.
    /// </summary>
    /// <returns>The file.</returns>
    private static FileUpload File() => new(Stream.Null, "users.xlsx", "application/octet-stream", 1);

    /// <summary>
    /// A new account with a position in the HR division of A.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The form.</returns>
    private UserFormDto New(string email) => new(email, "Новий", "Користувач", null, null, [Position], [], []);

    /// <summary>
    /// The card of the employee of A with an address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The form.</returns>
    private UserFormDto Card(string email) => new(email, _world.EmployeeA.LastName, _world.EmployeeA.FirstName, null, null, [Position], [], []);

    /// <summary>
    /// A row of an import.
    /// </summary>
    /// <param name="row">The number.</param>
    /// <param name="email">The address.</param>
    /// <param name="unit">The code of the unit, or <see langword="null"/> for no position.</param>
    /// <returns>The row.</returns>
    private UserSheetRow Row(int row, string email, string? unit) => new(row, email, "Імпорт", "Тест", null, null, unit, unit is null ? null : _world.Employee.Code, null, null);

    /// <summary>
    /// The HR specialist of A.
    /// </summary>
    /// <param name="limit">How many refused addresses a day allows.</param>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services Hr(int limit = 100) => _world.As(_world.HrA, services =>
    {
        _audit.Register(services);
        services.AddSingleton(Options.Create(new UserRateLimitOptions { ForeignAddresses = limit }));
    });
}
