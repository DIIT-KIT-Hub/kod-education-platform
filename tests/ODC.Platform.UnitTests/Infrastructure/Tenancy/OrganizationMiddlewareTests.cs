using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Authorization;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Members;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The permissions <see cref="OrganizationMiddleware"/> gives a request: a change reads them from the databases, a read
/// uses the cache of a minute, and nothing platform-wide is taken from the token because a database does not answer
/// (reviews PIPE-05, PIPE-06).
/// </summary>
/// <param name="database">The test databases of the class (the registry and the memberships are in the master).</param>
public sealed class OrganizationMiddlewareTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// What the person holds, as the databases say it now.
    /// </summary>
    private readonly ScriptedPermissions _held = new();

    [Fact]
    public async Task A_change_reads_the_members_permissions_again_and_a_read_uses_those_of_the_last_minute()
    {
        await using var services = Services();
        var person = await MemberAsync(services);
        _held.Here = [Permissions.Users.Manage];
        Assert.Equal([Permissions.Users.Manage], await PermissionsOfAsync(services, HttpMethods.Get, person));

        // Another server took the permission away: nothing told this one's cache.
        _held.Here = [];

        Assert.Equal([Permissions.Users.Manage], await PermissionsOfAsync(services, HttpMethods.Get, person));
        Assert.Equal(1, _held.ReadsHere);
        foreach (var method in new[] { HttpMethods.Post, HttpMethods.Put, HttpMethods.Delete, HttpMethods.Patch })
        {
            Assert.Empty(await PermissionsOfAsync(services, method, person));
        }

        Assert.Equal(5, _held.ReadsHere);
    }

    [Fact]
    public async Task A_platform_wide_permission_no_answering_organization_confirms_is_dropped_for_reads_too()
    {
        await using var services = Services();
        var person = await MemberAsync(services);
        _held.SomebodyIsSilent = true;
        _held.Everywhere = [Permissions.Roles.Manage];
        string[] token = [Permissions.Administration.AllOrganizations, Permissions.Roles.Manage];

        Assert.Equal([Permissions.Roles.Manage], await PermissionsOfAsync(services, HttpMethods.Get, person, token));
        Assert.Equal([Permissions.Roles.Manage], await PermissionsOfAsync(services, HttpMethods.Post, person, token));

        // The silent organization is not asked again at every read: once for the reads, once for the change.
        Assert.Equal([Permissions.Roles.Manage], await PermissionsOfAsync(services, HttpMethods.Get, person, token));
        Assert.Equal(2, _held.ReadsEverywhere);

        // It answers again: a change sees it at once, a read when the cache is forgotten.
        _held.SomebodyIsSilent = false;
        _held.Everywhere = token;
        Assert.Contains(Permissions.Administration.AllOrganizations, await PermissionsOfAsync(services, HttpMethods.Post, person, token));
        services.GetRequiredService<AccessCache>().Changed();
        Assert.Contains(Permissions.Administration.AllOrganizations, await PermissionsOfAsync(services, HttpMethods.Get, person, token));
    }

    /// <summary>
    /// Registers an organization and a person who works there.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <returns>The person.</returns>
    private static async Task<Guid> MemberAsync(ServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var organization = new Organization(Guid.NewGuid(), "ORG", "ORG", "odc_tests_org");
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), DateTimeOffset.UtcNow);
        var person = new User("member@odc.test", "Учасник", "У", null);
        master.Organizations.Add(organization);
        master.Users.Add(person);
        master.Memberships.Add(new Membership(person.Id, organization.Id, DateTimeOffset.UtcNow));
        await master.SaveChangesAsync(TestContext.Current.CancellationToken);
        return person.Id;
    }

    /// <summary>
    /// Sends a request of a person through the middleware.
    /// </summary>
    /// <param name="services">The services.</param>
    /// <param name="method">The HTTP method.</param>
    /// <param name="person">The person.</param>
    /// <param name="token">The permissions of the access token.</param>
    /// <returns>The permissions the request goes on with.</returns>
    private static async Task<List<string>> PermissionsOfAsync(ServiceProvider services, string method, Guid person, params string[] token)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var context = new DefaultHttpContext
        {
            RequestServices = provider,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Subject, person.ToString()), .. token.Select(static p => new Claim(AppClaimTypes.Permission, p))], "Jwt")),
        };
        context.Request.Method = method;
        List<string>? given = null;
        var middleware = new OrganizationMiddleware(passed =>
        {
            given = [.. passed.User.FindAll(AppClaimTypes.Permission).Select(static c => c.Value)];
            return Task.CompletedTask;
        });

        await middleware.InvokeAsync(
            context,
            provider.GetRequiredService<OrganizationRegistry>(),
            provider.GetRequiredService<OrganizationContext>(),
            provider.GetRequiredService<Memberships>(),
            provider.GetRequiredService<AccessCache>(),
            provider.GetRequiredService<OrganizationSchema>());

        Assert.NotNull(given);
        return given;
    }

    /// <summary>
    /// The services of the middleware on an emptied master.
    /// </summary>
    /// <returns>The services.</returns>
    private ServiceProvider Services()
    {
        database.Reset();
        return new ServiceCollection()
            .AddLogging()
            .AddMemoryCache()
            .AddDbContext<MasterDbContext>(o => database.UseMaster(o))
            .AddSingleton(TimeProvider.System)
            .AddScoped<OrganizationContext>()
            .AddScoped<Memberships>()
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationRegistry>()
            .AddSingleton<AccessCache>()
            .AddSingleton<IPermissionResolver>(_held)
            .AddSingleton<IAccountPermissions>(_held)
            .BuildServiceProvider();
    }

    /// <summary>
    /// What the databases answer about the person, and how often they were asked.
    /// </summary>
    private sealed class ScriptedPermissions : IPermissionResolver, IAccountPermissions
    {
        /// <summary>
        /// Gets or sets the permissions in the organization of the request.
        /// </summary>
        public string[] Here { get; set; } = [];

        /// <summary>
        /// Gets or sets the permissions over the organizations that answer.
        /// </summary>
        public string[] Everywhere { get; set; } = [];

        /// <summary>
        /// Gets or sets a value indicating whether one of the person's organizations does not answer.
        /// </summary>
        public bool SomebodyIsSilent { get; set; }

        /// <summary>
        /// Gets how often the organization of the request was read.
        /// </summary>
        public int ReadsHere { get; private set; }

        /// <summary>
        /// Gets how often every organization of the person was asked.
        /// </summary>
        public int ReadsEverywhere { get; private set; }

        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetEffectivePermissionsAsync(Guid userId, CancellationToken cancellationToken)
        {
            ReadsHere++;
            return Task.FromResult<IReadOnlySet<string>>(Here.ToHashSet(StringComparer.Ordinal));
        }

        /// <inheritdoc />
        public Task<IReadOnlyDictionary<Guid, IReadOnlySet<string>>> GetEffectivePermissionsAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
            => throw new NotSupportedException("The middleware asks about one person.");

        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetUnionAsync(Guid userId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlySet<string>>(Everywhere.ToHashSet(StringComparer.Ordinal));

        /// <inheritdoc />
        public Task<IReadOnlySet<string>> GetCompleteUnionAsync(Guid userId, CancellationToken cancellationToken)
        {
            ReadsEverywhere++;
            return SomebodyIsSilent ? throw new OrganizationUnavailableException("An organization does not answer.") : GetUnionAsync(userId, cancellationToken);
        }
    }
}
