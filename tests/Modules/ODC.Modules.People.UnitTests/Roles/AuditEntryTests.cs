using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.People.Audit.Queries.GetAuditEntry;
using ODC.Modules.People.Audit.Services;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.People.UnitTests.Roles;

/// <summary>
/// One entry of the audit log: who may read it in which trail, what it shows and how the read itself is audited.
/// </summary>
public sealed class AuditEntryTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The cabinet with organizations A (with subsidiary S) and B.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuditEntryTests"/> class on emptied PostgreSQL test databases.
    /// </summary>
    /// <param name="database">The test databases of the class.</param>
    public AuditEntryTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    public void Dispose() => _world.Dispose();

    [Fact]
    public async Task A_platform_administrator_reads_an_entry_of_any_trail_with_its_changes_and_people()
    {
        var platform = InPlatform(Entry("Вхід", user: _world.Admin.Id));
        var organization = InOrganization(Entry("Зміна", user: _world.HrA.Id, changesOf: _world.EmployeeA.Id));
        var admin = _world.As(_world.Admin);

        // The word is read in any case, and so is a code.
        foreach (var word in new[] { "platform", "PLATFORM" })
        {
            var shown = (await admin.SendAsync(new GetAuditEntryQuery(word, platform.Id))).Ok();
            Assert.Equal("Вхід", shown.Details);
            Assert.Null(shown.OrganizationCode);
            Assert.Equal(_world.Admin.Id, shown.Person?.Id);
            Assert.Empty(shown.Changes);
        }

        foreach (var code in new[] { _world.A.Code, _world.A.Code.ToLowerInvariant() })
        {
            var shown = (await admin.SendAsync(new GetAuditEntryQuery(code, organization.Id))).Ok();
            Assert.Equal((organization.Id, "Зміна", _world.A.Code), (shown.Id, shown.Details, shown.OrganizationCode));
            Assert.Equal(_world.HrA.Id, shown.Person?.Id);
            var change = Assert.Single(shown.Changes);
            Assert.Equal(("User", AuditChangeState.Modified), (change.Entity, change.State));
            Assert.Equal("Стара", change.Before?["LastName"]);
            Assert.Equal("Нова", change.After?["LastName"]);
            Assert.Equal(_world.EmployeeA.Id, change.Person?.Id);
        }

        // An entry is found only in the trail that holds it.
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetAuditEntryQuery(AuditLog.PlatformTrail, organization.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetAuditEntryQuery(_world.A.Code, platform.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetAuditEntryQuery(_world.A.Code, Guid.NewGuid()))).Failure());
    }

    [Fact]
    public async Task An_auditor_reads_the_own_trail_and_of_the_platforms_only_what_is_about_the_organization()
    {
        var own = InOrganization(Entry("Документ A"));
        var about = InPlatform(Entry("Паролі A змінено", organization: _world.A));
        var other = InPlatform(Entry("Паролі B змінено", organization: _world.B));
        var platform = InPlatform(Entry("Вхід платформного адміністратора"));
        var copy = InPlatform(Entry("Документ A").CopyFor(_world.A.Code));
        var auditor = _world.As(Auditor());

        Assert.Equal("Документ A", (await auditor.SendAsync(new GetAuditEntryQuery(_world.A.Code, own.Id))).Ok().Details);
        var shown = (await auditor.SendAsync(new GetAuditEntryQuery(AuditLog.PlatformTrail, about.Id))).Ok();
        Assert.Equal("Паролі A змінено", shown.Details);
        Assert.Null(shown.OrganizationCode);

        // Whatever else exists answers exactly as what does not.
        var unknown = await auditor.SendAsync(new GetAuditEntryQuery(_world.A.Code, Guid.NewGuid()));
        Assert.Equal(ErrorType.NotFound, unknown.Failure());
        foreach (var (trail, id) in new[]
        {
            (AuditLog.PlatformTrail, other.Id),
            (AuditLog.PlatformTrail, platform.Id),
            (AuditLog.PlatformTrail, copy.Id),
            (AuditLog.PlatformTrail, own.Id),
            (AuditLog.PlatformTrail, Guid.NewGuid()),
            (_world.A.Code, about.Id),
            (_world.B.Code, own.Id),
            ("NOBODY", own.Id),
        })
        {
            var refused = await auditor.SendAsync(new GetAuditEntryQuery(trail, id));
            Assert.Equal(unknown.Error, refused.Error);
        }
    }

    [Fact]
    public async Task A_read_is_audited_in_the_platforms_trail_and_in_the_organizations_naming_only_the_entry()
    {
        var organization = InOrganization(Entry("Таємний зміст"));
        var about = InPlatform(Entry("Паролі A змінено", organization: _world.A));
        var audit = new RecordingAudit();
        var admin = _world.As(_world.Admin, audit.Register);

        // The platform's trail, and what is not found: nothing in the organization's trail.
        (await admin.SendAsync(new GetAuditEntryQuery(AuditLog.PlatformTrail, about.Id))).Ok();
        Assert.Equal(ErrorType.NotFound, (await admin.SendAsync(new GetAuditEntryQuery(_world.A.Code, Guid.NewGuid()))).Failure());
        Assert.Equal((AuditActions.AuditViewed, $"Журнал: platform; запис: {about.Id}"), Assert.Single(audit.Entries));
        Assert.Empty(ReadsInOrganization());

        // An organization's trail: both trails say who read which entry, never what it holds.
        var details = $"Журнал: {_world.A.Code}; запис: {organization.Id}";
        (await admin.SendAsync(new GetAuditEntryQuery(_world.A.Code, organization.Id))).Ok();
        Assert.Equal((AuditActions.AuditViewed, details), audit.Entries[^1]);
        var read = Assert.Single(ReadsInOrganization());
        Assert.Equal((_world.Admin.Id, details), (read.UserId, read.Details));

        // An auditor's read of the platform's entry about the organization shows in the organization's trail too.
        var auditor = _world.As(Auditor(), audit.Register);
        (await auditor.SendAsync(new GetAuditEntryQuery(AuditLog.PlatformTrail, about.Id))).Ok();
        Assert.Equal(3, audit.Entries.Count);
        Assert.Equal(2, ReadsInOrganization().Count);

        // The entry of a read opens like any other.
        Assert.Equal(AuditActions.AuditViewed, (await auditor.SendAsync(new GetAuditEntryQuery(_world.A.Code, read.Id))).Ok().Action);
    }

    [Fact]
    public async Task An_entry_needs_the_permission_of_the_log()
    {
        var entry = InOrganization(Entry("Документ A"));

        var refused = await _world.As(_world.EmployeeA).SendAsync(new GetAuditEntryQuery(_world.A.Code, entry.Id));

        Assert.Equal(ErrorType.Forbidden, refused.Failure());
        Assert.Empty(ReadsInOrganization());
    }

    [Fact]
    public async Task The_trail_of_a_suspended_organization_is_not_found_and_of_a_silent_one_unavailable()
    {
        var entry = InOrganization(Entry("Документ"));
        _world.Master.Organizations.Single(o => o.Id == _world.B.Id).Suspend();
        await _world.Master.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.Admin).SendAsync(new GetAuditEntryQuery(_world.B.Code, entry.Id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await _world.As(_world.Admin).SendAsync(new GetAuditEntryQuery("NOBODY", entry.Id))).Failure());

        // "Not found" would deny an entry that may be there: the answer is 503, try later.
        var silent = _world.As(_world.Admin, static services => services.AddSingleton<IAcrossOrganizations>(static provider => new SingleOrganization(provider) { DatabaseOf = static _ => null }));
        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => silent.SendAsync(new GetAuditEntryQuery(_world.A.Code, entry.Id)));
    }

    /// <summary>
    /// Makes an entry.
    /// </summary>
    /// <param name="details">Its details.</param>
    /// <param name="user">Who acted, if anybody.</param>
    /// <param name="changesOf">The account whose last name it records as changed, if any.</param>
    /// <param name="organization">The organization it is about, if any.</param>
    /// <returns>The entry.</returns>
    private static AuditEntry Entry(string details, Guid? user = null, Guid? changesOf = null, OrganizationUnit? organization = null)
    {
        var entry = new AuditEntry(DateTimeOffset.UtcNow, AuditActions.SignIn, user, "Тест", organization is null ? null : nameof(Organization), organization?.Id.ToString(), details, "10.0.0.1");
        if (changesOf is { } account)
        {
            entry.RecordChanges($$"""[{"entity":"User","key":"{{account}}","state":"Modified","before":{"LastName":"Стара"},"after":{"LastName":"Нова"},"changed":["LastName"]}]""");
        }

        return entry;
    }

    /// <summary>
    /// Adds an auditor of organization A.
    /// </summary>
    /// <returns>The person.</returns>
    private User Auditor() => _world.AddPerson("auditor@example.com", (_world.AHr, _world.AddRole("auditor", Permissions.Audit.View), true));

    /// <summary>
    /// Writes an entry into the platform's trail.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The same entry.</returns>
    private AuditEntry InPlatform(AuditEntry entry)
    {
        _world.Master.AuditEntries.Add(entry);
        _world.Master.SaveChanges();
        return entry;
    }

    /// <summary>
    /// Writes an entry into the organization's trail.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <returns>The same entry.</returns>
    private AuditEntry InOrganization(AuditEntry entry)
    {
        _world.Db.AuditEntries.Add(entry);
        _world.Db.SaveChanges();
        return entry;
    }

    /// <summary>
    /// The reads of the log the organization's trail holds.
    /// </summary>
    /// <returns>The entries.</returns>
    private List<AuditEntry> ReadsInOrganization() => [.. _world.Db.AuditEntries.AsNoTracking().Where(static e => e.Action == AuditActions.AuditViewed)];
}
