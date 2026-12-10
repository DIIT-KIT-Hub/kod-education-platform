using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Identity.SignIn;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Databases;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;

namespace ODC.UnitTests.Platform.Infrastructure.Tenancy;

/// <summary>
/// Who the work in an organization's scope acts as: the server's own work stays the system in every scope it opens,
/// even when a request started it (review R4-Q05), and the mark ends with that work.
/// </summary>
public sealed class OrganizationScopesTests
{
    /// <summary>
    /// The person of the request.
    /// </summary>
    private static readonly Guid Person = Guid.NewGuid();

    [Fact]
    public async Task The_servers_own_work_acts_as_the_system_in_every_scope_it_opens_inside_a_request()
    {
        await using var services = Services(out var request);
        var scopes = services.GetRequiredService<OrganizationScopes>();
        var (first, second) = (Ready("FIRST"), Ready("SECOND"));
        (OrganizationAccess Access, Guid? User) outer = default, nested = default, attempted = default;

        // A reaction delivered right after the request, as the outbox does: the request's identity is still around.
        await OrganizationScopes.RunAsServerAsync(services.GetRequiredService<IServiceScopeFactory>(), first, async inside =>
        {
            outer = Who(inside);

            // Without the mark the nested scope would enter the request's person there (and fail: no permissions to
            // read in this container).
            nested = await scopes.RunAsync(second, static work => Task.FromResult(Who(work)));
            var (done, value) = await scopes.TryRunAsync(second, static work => Task.FromResult(Who(work)), TestContext.Current.CancellationToken);
            Assert.True(done);
            attempted = value;
        });

        Assert.Equal((OrganizationAccess.System, (Guid?)null), outer);
        Assert.Equal((OrganizationAccess.System, (Guid?)null), nested);
        Assert.Equal((OrganizationAccess.System, (Guid?)null), attempted);

        // The mark ends with the server's work: the request's own scopes keep the request's person.
        request.Items.Remove(OrganizationMiddleware.TokenPermissionsItem);
        var after = await scopes.RunAsync(second, static work => Task.FromResult(Who(work)));
        Assert.Equal((OrganizationAccess.System, (Guid?)Person), after);
    }

    /// <summary>
    /// Who a scope acts as.
    /// </summary>
    /// <param name="services">The scope's services.</param>
    /// <returns>The access to the organization and the signed-in person.</returns>
    private static (OrganizationAccess Access, Guid? User) Who(IServiceProvider services)
        => (services.GetRequiredService<OrganizationContext>().Access, services.GetRequiredService<ICurrentUser>().Id);

    /// <summary>
    /// An active organization with the latest schema.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The organization.</returns>
    private static Organization Ready(string code)
    {
        var organization = new Organization(Guid.NewGuid(), code, code, "odc_tests_" + code.ToLowerInvariant());
        organization.Migrated(OrganizationDatabaseAdmin.LatestMigration(), DateTimeOffset.UtcNow);
        return organization;
    }

    /// <summary>
    /// The services of a request of a signed-in person with the permissions of their token.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The services.</returns>
    private static ServiceProvider Services(out HttpContext request)
    {
        request = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(AppClaimTypes.Subject, Person.ToString())], "Jwt")),
        };
        request.Items[OrganizationMiddleware.TokenPermissionsItem] = new HashSet<string>(StringComparer.Ordinal) { "documents.view" };
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = request })
            .AddScoped<OrganizationContext>()
            .AddScoped<ICurrentUser, CurrentUser>()
            .AddSingleton<OrganizationSchema>()
            .AddSingleton<OrganizationScopes>()
            .BuildServiceProvider();
    }
}
