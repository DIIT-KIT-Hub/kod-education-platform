using System.Net;
using System.Text.Json;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.ExportUsers;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.People;

/// <summary>
/// User administration end to end: the invitation, the activation of the new account, and the organization scope of an
/// administrator of one organization.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class UserAdministrationTests(OdcApplication app)
{
    [Fact]
    public async Task A_new_employee_is_invited_activates_the_account_and_starts_working()
    {
        const string email = "new.employee@odc.local";
        using var admin = await app.Accounts.AdminAsync();

        var id = await UserAdministration.CreateUserAsync(admin, email, "FUND-PROJ", SystemRoles.Employee, "FUND");
        var invitation = await app.Mailbox.WaitForAsync(email);
        var waiting = await UserAdministration.FindAsync(admin, email, "FUND");
        Assert.True(waiting?.AwaitsActivation);

        using var employee = await app.Accounts.ActivateAsync(email, "New-Employee-Pass-42");

        Assert.Equal(id, employee.Context?.User?.Id);
        Assert.Contains("/account/activate", invitation.TextBody, StringComparison.Ordinal);
        using var documents = await employee.GetAsync("/api/v1/documents");
        Assert.Equal(HttpStatusCode.OK, documents.StatusCode);
        var active = await UserAdministration.FindAsync(admin, email, "FUND");
        Assert.False(active?.AwaitsActivation);
        Assert.True(active?.TwoFactorEnabled);
    }

    [Fact]
    public async Task A_taxpayer_number_is_searched_by_in_the_body_never_in_the_address()
    {
        // Review R2-Z01: an address is kept by the proxy's access log, so the lists of the addresses know no number; a
        // search and an export by it are POSTs, and only the platform administrator's.
        const string email = "holder.of.number@odc.local";
        using var admin = await app.Accounts.AdminAsync();
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        var number = TaxNumbers.Next();
        var id = await UserAdministration.CreateUserAsync(admin, email, "FUND-PROJ", SystemRoles.Employee, "FUND", number);

        var found = await admin.PostAsync<PagedResult<UserListItemDto>>("/o/FUND/api/v1/users/searches", new UserSearchRequestDto(number));
        Assert.Equal(id, Assert.Single(found.Items).Id);
        var elsewhere = await admin.PostAsync<PagedResult<UserListItemDto>>("/o/ORG/api/v1/users/searches", new UserSearchRequestDto(number));
        Assert.Empty(elsewhere.Items);
        var narrowed = await admin.PostAsync<PagedResult<UserListItemDto>>("/o/FUND/api/v1/users/searches", new UserSearchRequestDto(number, Search: "nobody"));
        Assert.Empty(narrowed.Items);

        using var export = await admin.PostAsync("/o/FUND/api/v1/user-exports", new UserExportRequestDto(number, SpreadsheetFormat.Csv));
        await ApiClient.ExpectAsync(export, HttpStatusCode.OK);
        var rows = await export.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains(email, rows, StringComparison.Ordinal);
        Assert.DoesNotContain(Demo.FundHead, rows, StringComparison.Ordinal);

        // The addresses no longer know the number: given there, it filters nothing (and refuses nobody).
        var ignored = await hr.GetAsync<PagedResult<UserListItemDto>>($"/api/v1/users?TaxNumber={number}");
        Assert.Contains(ignored.Items, static u => u.Email == Demo.Hr || u.Email == Demo.Director || u.Email == Demo.Engineer);

        using var refused = await hr.PostAsync("/api/v1/users/searches", new UserSearchRequestDto(number));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using var refusedExport = await hr.PostAsync("/api/v1/user-exports", new UserExportRequestDto(number, SpreadsheetFormat.Csv));
        Assert.Equal(HttpStatusCode.Forbidden, refusedExport.StatusCode);
        using var empty = await admin.PostAsync("/api/v1/users/searches", JsonSerializer.SerializeToElement(new { page = 1 }));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        using var emptyExport = await admin.PostAsync("/api/v1/user-exports", JsonSerializer.SerializeToElement(new { format = "Csv" }));
        Assert.Equal(HttpStatusCode.BadRequest, emptyExport.StatusCode);
    }

    [Fact]
    public async Task An_hr_specialist_sees_and_manages_only_the_people_of_their_organization()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);

        var fundHead = await UserAdministration.FindAsync(admin, Demo.FundHead, "FUND");
        Assert.NotNull(fundHead);

        // The platform administrator works in the fund through a copy of their profile, not as one of its people.
        Assert.Null(await UserAdministration.FindAsync(admin, "admin@odc.local", "FUND"));
        Assert.Null(await UserAdministration.FindAsync(admin, Demo.FundHead));
        Assert.NotNull(await UserAdministration.FindAsync(hr, Demo.Engineer));
        Assert.Null(await UserAdministration.FindAsync(hr, Demo.FundHead));

        using var card = await hr.GetAsync($"/api/v1/users/{fundHead.Id}");
        Assert.Equal(HttpStatusCode.NotFound, card.StatusCode);

        var units = await hr.GetAsync<List<ODC.SharedKernel.Dtos.UnitOptionDto>>("/api/v1/users/units");
        Assert.DoesNotContain(units, u => u.Code.StartsWith("FUND", StringComparison.Ordinal));
    }
}
