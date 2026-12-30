using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Platform.UnitTests.Infrastructure.Jobs;

/// <summary>
/// The work the server does as a person who is not there (<see cref="OrganizationScopes.RunAsPersonAsync"/>): only while the
/// person could do it at their browser, with their rights of this moment, and never as the system.
/// </summary>
/// <param name="database">The throwaway databases.</param>
public sealed class RunAsPersonTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The code of the refusal.
    /// </summary>
    private const string Refused = "job_person";

    /// <summary>
    /// Gets the token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_work_has_the_rights_of_the_person_in_that_organization()
    {
        using var world = new JobWorld(database);

        var inA = (await RunAsync(world, world.People.HrA, world.People.A, DescribeAsync)).Ok();
        var inB = (await RunAsync(world, world.People.HrA, world.People.B, DescribeAsync)).Ok();

        Assert.Equal(((Guid?)world.People.HrA.Id, OrganizationAccess.Member, true), (inA.User, inA.Access, inA.MayExport));

        // Both organizations share one database here, and with it the positions: what differs is told by the integration tests.
        Assert.Equal(((Guid?)world.People.HrA.Id, OrganizationAccess.Member), (inB.User, inB.Access));
        Assert.Equal((world.People.A.Id, world.People.B.Id), (inA.Organization, inB.Organization));
        Assert.Equal((JobWorld.Address, JobWorld.Browser, "uk-UA"), (inA.Address, inA.Browser, inA.Culture));
    }

    [Fact]
    public async Task A_right_given_or_taken_a_moment_ago_counts()
    {
        using var world = new JobWorld(database);
        Assert.True((await RunAsync(world, world.People.HrA, world.People.A, DescribeAsync)).Ok().MayExport);

        await world.ChangeHrAsync(Permissions.Documents.View);
        Assert.False((await RunAsync(world, world.People.HrA, world.People.A, DescribeAsync)).Ok().MayExport);

        await world.ChangeHrAsync(Permissions.Users.Export);
        Assert.True((await RunAsync(world, world.People.HrA, world.People.A, DescribeAsync)).Ok().MayExport);
    }

    [Fact]
    public async Task A_platform_administrator_works_where_they_have_no_position()
    {
        using var world = new JobWorld(database);

        var seen = (await RunAsync(world, world.People.Admin, world.People.B, DescribeAsync)).Ok();

        Assert.Equal(((Guid?)world.People.Admin.Id, OrganizationAccess.Platform, true), (seen.User, seen.Access, seen.MayExport));
    }

    [Theory]
    [InlineData("blocked")]
    [InlineData("awaiting activation")]
    [InlineData("erased")]
    [InlineData("another stamp")]
    [InlineData("no account")]
    [InlineData("no position")]
    [InlineData("a guest")]
    public async Task Nothing_runs_for_whoever_may_not_work_there(string state)
    {
        using var world = new JobWorld(database);
        var user = world.People.EmployeeB;
        await world.ChangeAsync(user, static u => u.SecurityStamp = "the stamp");
        var organization = world.People.B;
        var id = user.Id;
        switch (state)
        {
            case "blocked":
                await world.ChangeAsync(user, static u => u.SetActive(false));
                break;
            case "awaiting activation":
                await world.ChangeAsync(user, static u => u.PasswordHash = null);
                break;
            case "erased":
                await world.ChangeAsync(user, static u => u.Anonymize());
                break;
            case "another stamp":
                await world.ChangeAsync(user, static u => u.SecurityStamp = "a newer stamp");
                break;
            case "no account":
                id = Guid.NewGuid();
                break;
            case "no position":
                organization = world.People.A;
                break;
            default:
                organization = world.People.A;
                world.People.Master.Participations.Add(new Participation(user.Id, organization.Id, DateTimeOffset.UtcNow, admitted: true));
                await world.People.Master.SaveChangesAsync(Token);
                break;
        }

        var hasRun = false;
        var refused = await world.Get<OrganizationScopes>().RunAsPersonAsync(
            await world.OrganizationAsync(organization.Id),
            new PersonalWork(id, "uk", JwtTokenService.StampFingerprint("the stamp"), SteppedUp: true, null, null),
            _ =>
            {
                hasRun = true;
                return Task.FromResult(true);
            },
            Token);

        Assert.Equal((Refused, (ErrorType?)ErrorType.Forbidden), (refused.Error?.Code, refused.Error?.Type));
        Assert.False(hasRun);
    }

    [Fact]
    public async Task A_suspended_organization_is_not_worked_in()
    {
        using var world = new JobWorld(database);
        await world.SuspendAsync();

        await Assert.ThrowsAsync<OrganizationUnavailableException>(() => RunAsync(world, world.People.HrA, world.People.A, DescribeAsync));
    }

    [Fact]
    public async Task Work_inside_the_work_is_the_same_person_and_never_the_system()
    {
        using var world = new JobWorld(database);
        var scopes = world.Get<OrganizationScopes>();
        var inB = await world.OrganizationAsync(world.People.B.Id);

        var (member, guest) = (await RunAsync(world, world.People.HrA, world.People.A, async _ =>
        {
            // The walks over the organizations of the person do this: a list gathered from all of them, a holder looked for.
            var there = await scopes.RunAsync(inB, DescribeAsync);
            await world.EndMembershipAsync(world.People.HrA);
            var left = await scopes.RunAsync(await world.OrganizationAsync(), DescribeAsync);
            return (there, left);
        })).Ok();

        Assert.Equal(((Guid?)world.People.HrA.Id, OrganizationAccess.Member), (member.User, member.Access));
        Assert.Equal(JobWorld.Address, member.Address);

        // Whoever is no member there any more has nothing, instead of the powers of the server.
        Assert.Equal(((Guid?)world.People.HrA.Id, OrganizationAccess.Guest, false), (guest.User, guest.Access, guest.MayExport));
    }

    [Fact]
    public async Task The_server_is_the_system_again_after_the_work_and_inside_its_own()
    {
        using var world = new JobWorld(database);
        var scopes = world.Get<OrganizationScopes>();
        var organization = await world.OrganizationAsync();
        (await RunAsync(world, world.People.HrA, world.People.A, DescribeAsync)).Ok();
        var after = await scopes.RunAsync(organization, DescribeAsync);
        Assert.Equal(((Guid?)null, OrganizationAccess.System, false), (after.User, after.Access, after.MayExport));

        // A reaction to an event of the person's change is the server's, whoever made the change.
        Seen? reaction = null;
        (await RunAsync(world, world.People.HrA, world.People.A, async _ =>
        {
            await OrganizationScopes.RunAsServerAsync(world.Get<IServiceScopeFactory>(), organization, async services => reaction = await DescribeAsync(services));
            return true;
        })).Ok();
        Assert.Equal(((Guid?)null, OrganizationAccess.System, false), (reaction!.User, reaction.Access, reaction.MayExport));
    }

    [Fact]
    public async Task What_the_work_changes_is_audited_as_the_person()
    {
        using var world = new JobWorld(database);
        var person = world.People.HrA;

        (await RunAsync(world, person, world.People.A, static async services =>
        {
            var db = services.GetRequiredService<OrganizationDbContext>();
            var units = db.Set<OrganizationUnit>();
            units.Add(new OrganizationUnit("A-NEW", "Новий відділ", (await units.FirstAsync(static u => u.Code == "A-HR", Token)).TypeId, (await units.FirstAsync(static u => u.Code == "A", Token)).Id));
            services.GetRequiredService<IAuditLogger>().Add("tests.changed", "Unit", "A-NEW", null, AuditTrail.Organization);
            return await db.SaveChangesAsync(Token);
        })).Ok();

        var entry = Assert.Single(await world.AuditAsync("tests.changed"));
        Assert.Equal(((Guid?)person.Id, person.FullName), (entry.UserId, entry.UserName));
        Assert.Equal((JobWorld.Address, JobWorld.Browser), (entry.IpAddress, entry.UserAgent));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_confirmation_of_the_order_goes_with_the_work_and_no_further(bool steppedUp)
    {
        using var world = new JobWorld(database);
        var confirmed = (await world.Get<OrganizationScopes>().RunAsPersonAsync(
            await world.OrganizationAsync(),
            new PersonalWork(world.People.HrA.Id, "en", null, steppedUp, null, null),
            static services => Task.FromResult((services.GetRequiredService<WorkConfirmation>().IsConfirmed, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)),
            Token)).Ok();

        Assert.Equal((steppedUp, "en"), confirmed);
        Assert.False(await world.AsServerAsync(static services => Task.FromResult(services.GetRequiredService<WorkConfirmation>().IsConfirmed)));
        Assert.Equal("uk", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
    }

    /// <summary>
    /// Works as a person who sits at their browser.
    /// </summary>
    /// <typeparam name="T">What the work answers.</typeparam>
    /// <param name="world">The cabinet.</param>
    /// <param name="user">The person.</param>
    /// <param name="organization">The organization, by its root unit.</param>
    /// <param name="work">The work.</param>
    /// <returns>The answer, or why nothing ran.</returns>
    private static async Task<Result<T>> RunAsync<T>(JobWorld world, User user, OrganizationUnit organization, Func<IServiceProvider, Task<T>> work)
        => await world.Get<OrganizationScopes>().RunAsPersonAsync(await world.OrganizationAsync(organization.Id), new PersonalWork(user.Id, "uk", null, SteppedUp: false, JobWorld.Address, JobWorld.Browser), work, Token);

    /// <summary>
    /// Tells who a unit of work is.
    /// </summary>
    /// <param name="services">Its services.</param>
    /// <returns>What it sees of itself.</returns>
    private static Task<Seen> DescribeAsync(IServiceProvider services)
    {
        var user = services.GetRequiredService<ICurrentUser>();
        var organization = services.GetRequiredService<OrganizationContext>();
        return Task.FromResult(new Seen(user.Id, organization.Require().Id, organization.Access, user.Has(Permissions.Users.Export), user.IpAddress, user.UserAgent, CultureInfo.CurrentUICulture.Name));
    }

    /// <summary>
    /// What a unit of work sees of itself.
    /// </summary>
    /// <param name="User">The person.</param>
    /// <param name="Organization">The organization.</param>
    /// <param name="Access">How they came to it.</param>
    /// <param name="MayExport">Whether they may export people.</param>
    /// <param name="Address">Their address.</param>
    /// <param name="Browser">Their browser.</param>
    /// <param name="Culture">The language of the texts.</param>
    private sealed record Seen(Guid? User, Guid Organization, OrganizationAccess Access, bool MayExport, string? Address, string? Browser, string Culture);
}
