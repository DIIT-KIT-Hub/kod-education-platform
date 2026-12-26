using System.Net;
using ODC.Modules.Identity.Auth.Commands.ChangePassword;
using ODC.Modules.Identity.Auth.Commands.SignIn;
using ODC.Modules.Identity.Auth.Dtos;
using ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;
using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.Modules.Identity.Auth.Sso.Domain;
using ODC.Modules.Identity.Auth.Sso.Dtos;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;
using ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;
using ODC.Modules.Identity.Profile.Queries.ListSignInLinks;
using ODC.Modules.People.Audit.Queries.ListAuditEntries;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Identity;

/// <summary>
/// The sign-in with the password of an organization's directory over HTTP, with a directory in the test's process: the usual
/// page and address, the authenticator as ever, and only a platform administrator sets a directory up, on a host the operator
/// allows.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DirectorySignInTests(OdcApplication app)
{
    /// <summary>
    /// The administration of the providers.
    /// </summary>
    private const string Providers = "/api/v1/sign-in-providers";

    /// <summary>
    /// The password in the directory.
    /// </summary>
    private const string Password = "Directory-Lantern-Harbour-26";

    [Fact]
    public async Task A_person_signs_in_with_the_directorys_password_and_changes_it_only_there()
    {
        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        var directory = (await admin.PostAsync<CreatedIdDto>(Providers, Settings(domain))).Id;
        var email = $"person@{domain}";
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee);
        app.LdapDirectory.Set($"Person {domain}", email, Password, FakeDirectory.SubjectOf(Guid.NewGuid()));

        // No button of its own: the page tells nobody which organizations have a directory.
        using var visitor = app.CreateApiClient();
        Assert.DoesNotContain(await visitor.GetAsync<List<SsoProviderDto>>("/api/v1/auth/sso/providers"), p => p.Id == directory);
        using var wrong = await visitor.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, "Wrong-Password-1", RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);

        // The first sign-in activates the invited account; the authenticator is set up as ever.
        using var person = await app.Accounts.SignInAsync(email, Password);
        Assert.Equal(email, person.Context?.User?.Email);
        Assert.True(Assert.Single(await person.GetAsync<List<SignInLinkDto>>("/api/v1/profile/sign-in-links")).IsDirectory);

        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=platform&Action=auth.&PageSize=100");
        var signedIn = Assert.Single(trail.Items, e => e.Action == "auth.sign-in" && e.UserId == person.Context?.User?.Id);
        Assert.Matches("^Вхід через «.+» \\(каталог LDAP\\) \\+ новий автентифікатор$", signedIn.Details);

        using var change = await person.PostAsync("/api/v1/auth/password", new ChangePasswordRequestDto(Password, "Another-Strong-Pass-77"));
        Assert.Equal("directory_password", await ApiClient.ProblemCodeAsync(change));

        // A directory that does not answer lets nobody in, and says so.
        app.LdapDirectory.IsDown = true;
        try
        {
            using var refused = await visitor.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, Password, RememberMe: false));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, refused.StatusCode);
            Assert.NotNull(refused.Headers.RetryAfter);
            Assert.Equal("directory_unavailable", await ApiClient.ProblemCodeAsync(refused));
        }
        finally
        {
            app.LdapDirectory.IsDown = false;
        }

        // The person's own browser signs in while strangers have locked the address for every other one.
        for (var i = 0; i < 6; i++)
        {
            using var stranger = app.CreateApiClient();
            using var guess = await stranger.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, $"Wrong-Password-{i}", RememberMe: false));
            Assert.Equal(HttpStatusCode.BadRequest, guess.StatusCode);
        }

        using var unknown = app.CreateApiClient();
        using var locked = await unknown.PostAsync("/api/v1/auth/login", new LoginRequestDto(email, Password, RememberMe: false));
        Assert.Equal(HttpStatusCode.BadRequest, locked.StatusCode);
        Assert.Equal(SignInStep.TwoFactor, (await person.PostAsync<LoginResponseDto>("/api/v1/auth/login", new LoginRequestDto(email, Password, RememberMe: false))).Next);

        await DeleteAsync(admin, directory);
    }

    [Fact]
    public async Task Only_a_platform_administrator_sets_a_directory_up_and_only_on_an_allowed_host()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var refused = await director.PostAsync($"{Providers}/directory-check", Check(null));
        Assert.Equal("permission_required", await ApiClient.ProblemCodeAsync(refused));

        using var admin = await app.Accounts.AdminAsync();
        var domain = NewDomain();
        await RefusesAsync(admin, Settings(domain) with { Issuer = "ldaps://dc9.company.example" }, "directory_host");
        await RefusesAsync(admin, Settings(domain) with { ClientSecret = "wrong-secret" }, "directory_credentials");
        await RefusesAsync(admin, Settings(domain) with { BaseDn = "OU=Nowhere,DC=company,DC=example" }, "directory_base");
        await RefusesAsync(admin, Settings(domain) with { ClientSecret = null }, "sign_in_provider_secret");
        var directory = (await admin.PostAsync<CreatedIdDto>(Providers, Settings(domain))).Id;

        // One domain belongs to one provider of any kind.
        await RefusesAsync(admin, Settings(domain), "sign_in_provider_domain_taken");

        // The password is never shown.
        using var list = await admin.GetAsync(Providers);
        Assert.DoesNotContain(FakeDirectory.ServicePassword, await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
        var providers = await ApiClient.ReadAsync<SignInProvidersDto>(list);
        Assert.Equal([FakeDirectory.Host], providers.DirectoryHosts);
        var shown = Assert.Single(providers.Items, p => p.Id == directory);
        Assert.Equal((IdentityProviderKind.Directory, FakeDirectory.BaseDn, DirectoryMailAttribute.Mail), (shown.Kind, shown.BaseDn, shown.MailAttribute));

        // The saved password goes only where it went before.
        await ApiClient.ExpectAsync(await admin.PostAsync($"{Providers}/directory-check", Check(directory)), HttpStatusCode.NoContent);
        using var elsewhere = await admin.PostAsync($"{Providers}/directory-check", Check(directory) with { BindDn = "CN=other,DC=company,DC=example" });
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);
        using var another = await admin.PutAsync($"{Providers}/{directory}", Settings(domain) with { ClientSecret = null, ClientId = "CN=other,DC=company,DC=example" });
        Assert.Equal("sign_in_provider_secret", await ApiClient.ProblemCodeAsync(another));

        app.Clock.Advance(TimeSpan.FromMinutes(11));
        using var stale = await admin.PostAsync($"{Providers}/directory-check", Check(directory));
        Assert.Equal("step_up_required", await ApiClient.ProblemCodeAsync(stale));
        await app.Accounts.ConfirmAsync(admin, OdcApplication.AdminEmail);
        await DeleteAsync(admin, directory);
    }

    /// <summary>
    /// A domain no other test uses.
    /// </summary>
    /// <returns>The domain.</returns>
    private static string NewDomain() => $"d{Guid.NewGuid():N}.example";

    /// <summary>
    /// The settings of the directory.
    /// </summary>
    /// <param name="domain">The domain.</param>
    /// <returns>The body.</returns>
    private static SignInProviderRequestDto Settings(string domain) => new(
        $"Каталог {Guid.NewGuid():N}",
        FakeDirectory.Address,
        FakeDirectory.ServiceDn,
        FakeDirectory.ServicePassword,
        [domain],
        IsEnabled: true,
        IdentityProviderKind.Directory,
        FakeDirectory.BaseDn,
        DirectoryMailAttribute.Mail);

    /// <summary>
    /// A check of the connection with the saved password.
    /// </summary>
    /// <param name="directory">The saved directory.</param>
    /// <returns>The body.</returns>
    private static CheckSignInDirectoryRequestDto Check(Guid? directory)
        => new(directory, FakeDirectory.Address, FakeDirectory.ServiceDn, null, FakeDirectory.BaseDn, DirectoryMailAttribute.Mail);

    /// <summary>
    /// Checks that a directory is not created.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="code">The error.</param>
    /// <returns>A task.</returns>
    private static async Task RefusesAsync(ApiClient admin, SignInProviderRequestDto settings, string code)
    {
        using var response = await admin.PostAsync(Providers, settings);
        Assert.Equal(code, await ApiClient.ProblemCodeAsync(response));
    }

    /// <summary>
    /// Deletes a directory: the host and its limit of ten serve every test.
    /// </summary>
    /// <param name="admin">The platform administrator.</param>
    /// <param name="directory">The directory.</param>
    /// <returns>A task.</returns>
    private static async Task DeleteAsync(ApiClient admin, Guid directory)
        => await ApiClient.ExpectAsync(await admin.DeleteAsync($"{Providers}/{directory}"), HttpStatusCode.NoContent);
}
