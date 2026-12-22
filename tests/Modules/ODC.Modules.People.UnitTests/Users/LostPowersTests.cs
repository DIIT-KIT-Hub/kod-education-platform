using ODC.Modules.People.Users.Commands.ImportUsers;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.UnitTests.Users;

/// <summary>
/// A change of positions or individual permissions that takes a platform-wide permission away ends the sign-ins of its
/// holder (JWT-01): an access token issued before still names it.
/// </summary>
public sealed class LostPowersTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with two organizations.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// The recorded calls of the identity service.
    /// </summary>
    private readonly ScriptedIdentity _identity;

    /// <summary>
    /// Initializes a new instance of the <see cref="LostPowersTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases.</param>
    public LostPowersTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
        _identity = new ScriptedIdentity(_world.Master);
    }

    /// <summary>
    /// Gets the calls that ended sign-ins.
    /// </summary>
    private IEnumerable<string> Ended => _identity.Calls.Where(static c => c.StartsWith("InvalidateSessions", StringComparison.Ordinal) || c.StartsWith("EndOtherSessions", StringComparison.Ordinal));

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_new_position_without_the_power_ends_the_sign_ins_and_one_that_keeps_it_does_not()
    {
        await UpdateAsync(_world.Admin, _world.StewardA, [], new PositionInputDto(_world.A.Id, _world.Steward.Id, "Інша посада", true));
        await UpdateAsync(_world.Admin, _world.EmployeeA, [], new PositionInputDto(_world.A.Id, _world.Employee.Id, null, true));
        Assert.Empty(Ended);

        await UpdateAsync(_world.Admin, _world.StewardA, [], new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true));

        Assert.Equal([$"InvalidateSessions {_world.StewardA.Email}"], Ended);
    }

    [Fact]
    public async Task An_individual_permission_taken_away_ends_the_sign_ins()
    {
        var position = new PositionInputDto(_world.AHr.Id, _world.Employee.Id, null, true);
        await UpdateAsync(_world.Admin, _world.EmployeeA, [Permissions.Tickets.Manage], position);
        Assert.Empty(Ended);

        await UpdateAsync(_world.Admin, _world.EmployeeA, [], position);

        Assert.Equal([$"InvalidateSessions {_world.EmployeeA.Email}"], Ended);
    }

    [Fact]
    public async Task An_administrator_who_leaves_the_organization_loses_the_sign_ins()
    {
        var other = _world.AddPerson("second.admin@example.com", (_world.A, _world.Administrator, true));

        await UpdateAsync(_world.Admin, other, []);

        Assert.Equal([$"InvalidateSessions {other.Email}"], Ended);
    }

    [Fact]
    public async Task The_import_ends_them_too()
    {
        _world.SheetRows = [new UserSheetRow(2, _world.StewardA.Email!, "Імпорт", "Тест", null, null, "A-HR", _world.Employee.Code, null, null)];

        var report = (await _world.As(_world.Admin, _identity.Register).SendAsync(new ImportUsersCommand(new FileUpload(Stream.Null, "users.csv", "application/octet-stream", 1), DryRun: false))).Ok();

        Assert.True(report.Applied);
        Assert.Equal([$"InvalidateSessions {_world.StewardA.Email}"], Ended);
    }

    [Fact]
    public async Task Whoever_gives_up_their_own_power_keeps_the_sign_in_they_work_in()
    {
        _world.AddPerson("second.admin@example.com", (_world.A, _world.Administrator, true));

        await UpdateAsync(_world.Admin, _world.Admin, [], new PositionInputDto(_world.A.Id, _world.Employee.Id, null, true));

        Assert.Equal([$"EndOtherSessions {_world.Admin.Email}"], Ended);
    }

    /// <summary>
    /// Saves the card of an account.
    /// </summary>
    /// <param name="actor">Who saves it.</param>
    /// <param name="user">The account.</param>
    /// <param name="granted">The individual permissions.</param>
    /// <param name="positions">The positions.</param>
    /// <returns>A task.</returns>
    private async Task UpdateAsync(User actor, User user, IReadOnlyList<string> granted, params PositionInputDto[] positions)
        => Assert.True((await _world.As(actor, _identity.Register).SendAsync(new UpdateUserCommand(
            user.Id,
            new UserFormDto(user.Email!, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, positions, granted, [])))).IsSuccess);
}
