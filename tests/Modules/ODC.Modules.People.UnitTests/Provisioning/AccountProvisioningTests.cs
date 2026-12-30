using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.People.Contracts.Dtos;
using ODC.Modules.People.Contracts.Services;
using ODC.Modules.People.Provisioning.Domain;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Provisioning;

/// <summary>
/// What an organization's identity system may do with accounts through a provisioning connection, and what it never touches.
/// </summary>
public sealed class AccountProvisioningTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The person the tests provision.
    /// </summary>
    private static readonly ProvisionedProfileDto Olena = new("olena@example.com", "Коваль", "Олена", null, null, "42", true);

    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// What was audited.
    /// </summary>
    private readonly RecordingAudit _audit = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountProvisioningTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public AccountProvisioningTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_person_is_created_in_the_unit_and_the_role_of_the_connection_invited_and_marked()
    {
        var source = Source();

        var created = (await Provisioning().CreateAsync(source, Olena, Token)).Ok();

        Assert.Equal(Olena, created.Profile);
        var user = await _world.Master.Users.SingleAsync(u => u.Id == created.Id, Token);
        Assert.True(user.AwaitsActivation);
        Assert.Null(user.TaxNumber);
        var position = Assert.Single(_world.PositionsOf(user));
        Assert.Equal((_world.AHr.Id, _world.Employee.Id, true), (position.OrganizationUnitId, position.RoleId, position.IsPrimary));
        var mark = await _world.Master.Set<ProvisionedAccount>().SingleAsync(a => a.UserId == user.Id, Token);
        Assert.Equal((source.ConnectionId, "42"), (mark.ConnectionId, mark.ExternalId));
        Assert.Contains(AuditActions.ScimUserCreated, _audit.Actions());
        Assert.Single(_world.Emails.Sent);
    }

    [Fact]
    public async Task A_creation_cut_off_before_the_position_still_invites_the_person_when_it_is_sent_again()
    {
        // Review R10-E01: the repeated request answered 201, and nobody told the person of the account.
        var (provisioning, source) = (Provisioning(), Source());
        var created = (await provisioning.CreateAsync(source, Olena, Token)).Ok();

        // What a creation cut off after the account was saved leaves: no position and no invitation.
        var member = await _world.Db.Members.Include(static m => m.Positions).SingleAsync(m => m.Id == created.Id, Token);
        member.SetPositions([]);
        await _world.Db.SaveChangesAsync(Token);
        _world.Emails.Sent.Clear();

        Assert.Equal(created.Id, (await provisioning.CreateAsync(source, Olena, Token)).Ok().Id);

        Assert.Single(_world.Emails.Sent);
    }

    [Fact]
    public async Task A_taken_address_answers_alike_whoever_has_it()
    {
        var provisioning = Provisioning();

        foreach (var holder in new[] { _world.EmployeeA, _world.EmployeeB, _world.Admin })
        {
            var refused = await provisioning.CreateAsync(Source(), Olena with { Email = holder.Email! }, Token);
            Assert.Equal((ErrorType.Conflict, ProvisioningCodes.Uniqueness), (refused.Error?.Type, refused.Error?.Code));
        }

        Assert.Empty(await _world.Master.Set<ProvisionedAccount>().ToListAsync(Token));
    }

    [Fact]
    public async Task Guessing_the_addresses_of_other_organizations_ends_with_the_limit_of_a_day()
    {
        var provisioning = Provisioning(foreignAddresses: 1);
        var source = Source();
        var elsewhere = Olena with { Email = _world.AddPerson("elsewhere@example.com").Email! };

        Assert.Equal(ProvisioningCodes.Uniqueness, (await provisioning.CreateAsync(source, elsewhere, Token)).Error?.Code);
        Assert.Equal(ErrorType.TooManyRequests, (await provisioning.CreateAsync(source, elsewhere, Token)).Failure());

        // A free address answers alike then.
        Assert.Equal(ErrorType.TooManyRequests, (await provisioning.CreateAsync(source, Olena, Token)).Failure());
        Assert.DoesNotContain(_audit.Entries, e => e.Details?.Contains(elsewhere.Email, StringComparison.OrdinalIgnoreCase) == true);
    }

    [Fact]
    public async Task An_external_identifier_belongs_to_one_person_of_a_connection()
    {
        var (provisioning, source) = (Provisioning(), Source());
        (await provisioning.CreateAsync(source, Olena, Token)).Ok();

        Assert.Equal(ProvisioningCodes.Uniqueness, (await provisioning.CreateAsync(source, Olena with { Email = "ihor@example.com" }, Token)).Error?.Code);
    }

    [Fact]
    public async Task A_change_writes_the_profile_and_the_state_and_an_unchanged_person_writes_nothing()
    {
        var (provisioning, source) = (Provisioning(), Source());
        var created = (await provisioning.CreateAsync(source, Olena, Token)).Ok();
        _audit.Entries.Clear();

        Assert.Equal(created.Version, (await provisioning.ChangeAsync(source, created.Id, created.Version, Olena, Token)).Ok().Version);
        Assert.Empty(_audit.Entries);

        var changed = (await provisioning.ChangeAsync(source, created.Id, created.Version, Olena with { LastName = "Мельник", PhoneNumber = "+380441234567" }, Token)).Ok();
        Assert.NotEqual(created.Version, changed.Version);
        var blocked = (await provisioning.ChangeAsync(source, created.Id, null, changed.Profile with { IsActive = false }, Token)).Ok();
        Assert.False(blocked.Profile.IsActive);
        Assert.Equal([AuditActions.ScimUserUpdated, AuditActions.ScimUserBlocked], _audit.Actions());

        Assert.Equal(ProvisioningCodes.VersionMismatch, (await provisioning.ChangeAsync(source, created.Id, created.Version, Olena, Token)).Error?.Code);
    }

    [Fact]
    public async Task Nobody_the_connection_did_not_create_is_seen_or_changed()
    {
        var (provisioning, source) = (Provisioning(), Source());
        var created = (await provisioning.CreateAsync(source, Olena, Token)).Ok();
        var other = Source();

        Assert.Equal(1, (await provisioning.ListAsync(source, new ProvisionedFilterDto(null, null), 0, 100, Token)).Total);
        Assert.Equal(0, (await provisioning.ListAsync(source, new ProvisionedFilterDto(_world.EmployeeA.Email, null), 0, 100, Token)).Total);
        foreach (var (asked, id) in new[] { (source, _world.EmployeeA.Id), (source, _world.EmployeeB.Id), (other, created.Id) })
        {
            Assert.Null(await provisioning.FindAsync(asked, id, Token));
            Assert.Equal(ErrorType.NotFound, (await provisioning.ChangeAsync(asked, id, null, Olena, Token)).Failure());
            Assert.Equal(ErrorType.NotFound, (await provisioning.RemoveAsync(asked, id, null, Token)).Failure());
        }
    }

    [Fact]
    public async Task A_person_given_more_than_the_role_of_the_connection_or_working_elsewhere_is_out_of_its_reach()
    {
        var (provisioning, source) = (Provisioning(), Source());
        var promoted = (await provisioning.CreateAsync(source, Olena, Token)).Ok();
        var shared = (await provisioning.CreateAsync(source, Olena with { Email = "ihor@example.com", ExternalId = "43" }, Token)).Ok();
        var member = await _world.Db.Members.Include(static m => m.PermissionOverrides).SingleAsync(m => m.Id == promoted.Id, Token);
        member.SetPermissionOverrides([Permissions.Users.Manage], []);
        await _world.Db.SaveChangesAsync(Token);
        _world.WorksElsewhere(await _world.Master.Users.SingleAsync(u => u.Id == shared.Id, Token), _world.B.Id);

        foreach (var account in new[] { promoted, shared })
        {
            Assert.Equal(ProvisioningCodes.Protected, (await provisioning.ChangeAsync(source, account.Id, null, account.Profile with { IsActive = false }, Token)).Error?.Code);
            Assert.Equal(ProvisioningCodes.Protected, (await provisioning.RemoveAsync(source, account.Id, null, Token)).Error?.Code);
            Assert.True((await _world.Master.Users.AsNoTracking().SingleAsync(u => u.Id == account.Id, Token)).IsActive);
        }
    }

    [Fact]
    public async Task A_removal_blocks_takes_only_the_position_of_the_connection_and_a_new_connection_may_bring_the_person_back()
    {
        var (provisioning, source) = (Provisioning(), Source());
        var created = (await provisioning.CreateAsync(source, Olena, Token)).Ok();
        var user = await _world.Master.Users.SingleAsync(u => u.Id == created.Id, Token);
        var member = await _world.Db.Members.Include(static m => m.Positions).SingleAsync(m => m.Id == created.Id, Token);
        member.SetPositions([(_world.AHr.Id, _world.Employee.Id, null, true), (_world.A.Id, _world.Employee.Id, "Радник", false)]);
        await _world.Db.SaveChangesAsync(Token);

        Assert.True((await provisioning.RemoveAsync(source, created.Id, null, Token)).IsSuccess);

        Assert.False(user.IsActive);
        Assert.Equal(_world.A.Id, Assert.Single(_world.PositionsOf(user)).OrganizationUnitId);
        Assert.Null(await provisioning.FindAsync(source, created.Id, Token));

        var next = Source() with { Former = [source.ConnectionId] };
        Assert.Equal(created.Id, (await provisioning.CreateAsync(next, Olena, Token)).Ok().Id);
        Assert.True(user.IsActive);
        Assert.Equal(2, _world.PositionsOf(user).Count);
    }

    [Fact]
    public async Task A_role_that_got_power_over_people_stops_the_connection()
    {
        var role = _world.AddRole("growing", Permissions.Documents.View);
        var source = Source() with { RoleId = role.Id };
        role.SetPermissions([Permissions.Documents.View, Permissions.Users.Manage]);
        await _world.Master.SaveChangesAsync(Token);

        Assert.Equal(ProvisioningCodes.Target, (await Provisioning().CreateAsync(source, Olena, Token)).Error?.Code);
    }

    /// <summary>
    /// A connection for the HR division of A.
    /// </summary>
    /// <returns>The connection, another one every time.</returns>
    private ProvisioningSourceDto Source() => new(Guid.NewGuid(), "Каталог", _world.AHr.Id, _world.Employee.Id, []);

    /// <summary>
    /// The contract of the module in organization A, for a caller without any permission: the rules never ask for one.
    /// </summary>
    /// <param name="foreignAddresses">How many refused addresses a day has.</param>
    /// <returns>The contract.</returns>
    private IAccountProvisioning Provisioning(int foreignAddresses = 100)
        => _world.As(_world.EmployeeA, [], services =>
        {
            services.AddSingleton(Options.Create(new RateLimitOptions { ForeignAddresses = foreignAddresses }));
            _audit.Register(services);
        }).Get<IAccountProvisioning>();
}
