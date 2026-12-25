using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Access;
using NewPermissions = ODC.Web.Migrations.Master._20261225162839_NewPermissionsOfPredefinedRoles;

namespace ODC.Web.UnitTests.Migrations;

/// <summary>
/// The migration that gives the permissions of the document flow to the predefined roles of a cabinet that exists: its
/// statement run on PostgreSQL over roles as such a cabinet has them.
/// </summary>
/// <param name="database">The databases.</param>
public sealed class PredefinedRolePermissionsTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// What every role of the test holds before the migration.
    /// </summary>
    private static readonly string[] Before = [Permissions.Documents.View, Permissions.Documents.Create];

    /// <summary>
    /// What the head of an organization and the records clerk both get.
    /// </summary>
    private static readonly string[] Office =
    [
        Permissions.Documents.ManageTypes, Permissions.Documents.Acquaint, Permissions.Documents.Import, Permissions.Documents.Control,
        Permissions.Documents.Register, Permissions.Documents.ManageJournals, Permissions.Documents.KeepCaseFiles,
        Permissions.Counterparties.Manage, Permissions.Appeals.Manage,
    ];

    [Fact]
    public async Task The_predefined_roles_get_what_a_new_cabinet_gives_them_and_nothing_else_changes()
    {
        var token = TestContext.Current.CancellationToken;
        database.Reset();
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            foreach (var definition in SystemRoles.All.Where(static d => d.Code != SystemRoles.Administrator))
            {
                // The head already holds one of the permissions: an administrator gave it by hand.
                var role = new Role(definition.Code, definition.SourceName, null, isSystem: true);
                role.SetPermissions(definition.Code == SystemRoles.Head ? [.. Before, Permissions.Documents.ManageTypes] : Before);
                master.Roles.Add(role);
            }

            var own = new Role("dean", "Декан", null, isSystem: false);
            own.SetPermissions([.. Before, Permissions.Documents.ViewUnit]);
            master.Roles.Add(own);
            await master.SaveChangesAsync(token);
        }

        // Twice: what a role already holds stays as it is.
        var statement = Assert.IsType<SqlOperation>(Assert.Single(new NewPermissions().UpOperations)).Sql;
        await using (var master = new MasterDbContext(database.MasterOptions))
        {
            await master.Database.ExecuteSqlRawAsync(statement, token);
            await master.Database.ExecuteSqlRawAsync(statement, token);
        }

        await using var read = new MasterDbContext(database.MasterOptions);
        var held = (await read.Roles.AsNoTracking().Include(static r => r.Permissions).ToListAsync(token))
            .ToDictionary(static r => r.Code, static r => r.Permissions.Select(static p => p.ClaimValue).Order(StringComparer.Ordinal).ToList());

        AssertHolds(held, SystemRoles.Head, [.. Office, Permissions.Documents.Resolve, Permissions.Documents.Destroy]);
        AssertHolds(held, SystemRoles.RecordsClerk, Office);
        AssertHolds(held, SystemRoles.DeputyHead, [Permissions.Documents.Resolve, Permissions.Documents.Control, Permissions.Appeals.View]);
        AssertHolds(held, SystemRoles.HeadOfUnit, [Permissions.Documents.Resolve, Permissions.Appeals.View]);
        AssertHolds(held, SystemRoles.DeputyHeadOfUnit, [Permissions.Documents.Resolve]);
        AssertHolds(held, SystemRoles.HrSpecialist, []);
        AssertHolds(held, SystemRoles.Employee, []);
        AssertHolds(held, SystemRoles.External, []);
        AssertHolds(held, "dean", [Permissions.Documents.ViewUnit]);

        // Every value is a permission the cabinet knows, and the seal, the API keys and the webhooks go to nobody.
        var all = held.Values.SelectMany(static p => p).ToHashSet(StringComparer.Ordinal);
        Assert.DoesNotContain(all, static p => !Permissions.Codes.Contains(p));
        Assert.DoesNotContain(Permissions.Documents.Seal, all);
        Assert.DoesNotContain(Permissions.Integrations.Use, all);
        Assert.DoesNotContain(Permissions.Integrations.Manage, all);
    }

    /// <summary>
    /// Checks that a role holds what it held before and exactly the given permissions more, each once.
    /// </summary>
    /// <param name="held">The permissions of every role by its code.</param>
    /// <param name="role">The role's code.</param>
    /// <param name="given">What the migration gives it.</param>
    private static void AssertHolds(Dictionary<string, List<string>> held, string role, string[] given)
        => Assert.Equal(Before.Concat(given).Order(StringComparer.Ordinal), held[role]);
}
