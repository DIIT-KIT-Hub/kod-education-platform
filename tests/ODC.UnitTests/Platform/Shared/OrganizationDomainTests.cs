using ODC.Platform.Infrastructure.Tenancy.Lifecycle;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.SharedKernel.Domain;

namespace ODC.UnitTests.Platform.Shared;

/// <summary>
/// The rules of an organization of the registry without a database: its names, states, secrets and schema version.
/// </summary>
public sealed class OrganizationDomainTests
{
    [Fact]
    public void An_organization_keeps_an_upper_case_code_and_trimmed_names()
    {
        var organization = new Organization(Guid.CreateVersion7(), " fund-2 ", "  Фонд  ", "odc_org_fund_2", "  ");

        Assert.Equal(("FUND-2", "Фонд", (string?)null, "odc_org_fund_2"), (organization.Code, organization.Name, organization.ShortName, organization.DatabaseName));
        Assert.True(organization.IsActive);
        Assert.Throws<DomainException>(() => new Organization(Guid.CreateVersion7(), "фонд", "Фонд", "odc_org_fund"));
        Assert.Throws<DomainException>(() => new Organization(Guid.CreateVersion7(), "FUND", "Фонд", new string('a', Organization.DatabaseNameMaxLength + 1)));
    }

    [Fact]
    public void Renaming_changes_the_code_and_the_names_by_the_same_rules()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");

        organization.Rename("new", "Нова назва", "НН");

        Assert.Equal(("NEW", "Нова назва", (string?)"НН"), (organization.Code, organization.Name, organization.ShortName));
        Assert.Throws<DomainException>(() => organization.Rename("a b", "Назва", null));
        Assert.Throws<DomainException>(() => organization.Rename("ORG", " ", null));
        Assert.Equal("NEW", organization.Code);
    }

    [Fact]
    public void A_new_organization_is_created_then_active_suspended_resumed_and_deleted_only_when_suspended()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");
        organization.BeginCreation("owner", "app", "files");
        Assert.Equal((OrganizationState.Creating, "owner", "app", "files"), (organization.State, organization.OwnerPassword, organization.AppPassword, organization.FileKey));
        Assert.False(organization.IsActive);

        organization.Activate();
        Assert.Equal("Спершу призупиніть організацію.", Assert.Throws<DomainException>(organization.BeginDeletion).Message);
        Assert.Throws<DomainException>(organization.EnsureRestorable);
        organization.Suspend();
        Assert.Equal("Призупинити можна лише активну організацію.", Assert.Throws<DomainException>(organization.Suspend).Message);
        organization.EnsureRestorable();
        organization.Activate();
        organization.Suspend();
        organization.BeginDeletion();

        Assert.Equal(OrganizationState.Deleting, organization.State);
        Assert.Equal("Організацію вже видаляють.", Assert.Throws<DomainException>(organization.Activate).Message);
        Assert.Throws<DomainException>(organization.BeginDeletion);
    }

    [Fact]
    public void A_creation_keeps_the_choice_of_the_root_unit_and_records_its_steps()
    {
        // Reviews I8.1 and I7.7: the choice is kept from the registration, the steps show the progress.
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");
        Assert.Throws<InvalidOperationException>(() => organization.Advance(OrganizationCreationStep.Database));
        var type = Guid.CreateVersion7();
        var requester = Guid.CreateVersion7();

        organization.BeginCreation("owner", "app", "files", type, 42, requester);
        Assert.Equal((type, 42, requester, (OrganizationCreationStep?)OrganizationCreationStep.Queued), (organization.RootTypeId, organization.RootSortOrder, organization.RequestedBy, organization.CreationStep));
        organization.Advance(OrganizationCreationStep.Schema);
        Assert.Equal(OrganizationCreationStep.Schema, organization.CreationStep);

        organization.Activate();
        Assert.Null(organization.CreationStep);
        Assert.Throws<InvalidOperationException>(() => organization.Advance(OrganizationCreationStep.Structure));
    }

    [Fact]
    public async Task Signals_of_new_organizations_wake_the_background_work_once()
    {
        using var queue = new OrganizationCreationQueue();
        Assert.False(await queue.WaitAsync(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken));

        queue.Signal();
        queue.Signal();

        Assert.True(await queue.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
        Assert.False(await queue.WaitAsync(TimeSpan.FromMilliseconds(10), TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_creation_under_way_is_not_deleted_under_its_feet()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");
        organization.BeginCreation(null, null, "files");

        Assert.Throws<DomainException>(organization.BeginDeletion);

        Assert.Equal(OrganizationState.Creating, organization.State);
        Assert.Throws<ArgumentException>(() => organization.BeginCreation(null, null, string.Empty));
    }

    [Fact]
    public void The_key_of_the_files_is_kept_once()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");

        organization.KeepFilesWith("first");
        organization.KeepFilesWith("second");

        Assert.Equal("first", organization.FileKey);
        Assert.Throws<ArgumentException>(() => organization.KeepFilesWith(string.Empty));
    }

    [Fact]
    public void A_password_change_has_two_phases_and_runs_once_at_a_time()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");
        organization.BeginCreation("owner-1", "app-1", "files");
        Assert.Throws<DomainException>(() => organization.BeginPasswordChange("owner-2", "app-2"));
        organization.Activate();
        Assert.Throws<InvalidOperationException>(organization.CompletePasswordChange);

        organization.BeginPasswordChange("owner-2", "app-2");
        Assert.Equal(("owner-1", "app-1", "owner-2", "app-2"), (organization.OwnerPassword, organization.AppPassword, organization.PendingOwnerPassword, organization.PendingAppPassword));
        Assert.Equal("Паролі цієї організації вже змінюють.", Assert.Throws<DomainException>(() => organization.BeginPasswordChange("owner-3", "app-3")).Message);
        organization.CompletePasswordChange();

        Assert.Equal(("owner-2", "app-2", (string?)null, (string?)null), (organization.OwnerPassword, organization.AppPassword, organization.PendingOwnerPassword, organization.PendingAppPassword));
        organization.Suspend();
        organization.BeginPasswordChange("owner-3", "app-3");
        organization.AbandonPasswordChange();
        Assert.Equal(("owner-2", (string?)null), (organization.OwnerPassword, organization.PendingOwnerPassword));
        Assert.Throws<ArgumentException>(() => organization.BeginPasswordChange(string.Empty, "app"));
    }

    [Fact]
    public void A_migration_records_the_schema_version_and_its_time()
    {
        var organization = new Organization(Guid.CreateVersion7(), "ORG", "Організація", "odc_org_org");
        var at = new DateTimeOffset(2026, 11, 11, 9, 0, 0, TimeSpan.Zero);

        organization.Migrated("20261111_InitialCreate", at);

        Assert.Equal(("20261111_InitialCreate", (DateTimeOffset?)at), (organization.SchemaVersion, organization.MigratedAt));
        Assert.Throws<ArgumentException>(() => organization.Migrated(new string('x', Organization.SchemaVersionMaxLength + 1), at));
        Assert.Throws<ArgumentException>(() => organization.Migrated(string.Empty, at));
    }
}
