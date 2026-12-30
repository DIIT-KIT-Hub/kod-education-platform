using System.Net;
using System.Text.Json;
using ODC.Modules.Communication.Chats.Commands.CreateGroupChat;
using ODC.Modules.Communication.Chats.Commands.OpenDirectChat;
using ODC.Modules.Communication.Chats.Dtos;
using ODC.Modules.Communication.Chats.Queries.ListChats;
using ODC.Modules.Documents.Home.Queries.GetDashboard;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.Queries.CountUnreadNotifications;
using ODC.Modules.People.Audit.Dtos;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// A person's work gathered from every organization they work in or take part in (the home page, notifications, chats),
/// people of other organizations in the pickers and the double audit of a platform administrator's work in another organization.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class CrossOrganizationTests(OdcApplication app)
{
    [Fact]
    public async Task The_start_context_names_the_organization_and_where_the_user_may_go()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var admin = await app.Accounts.AdminAsync();

        var context = await engineer.RefreshContextAsync();
        Assert.Equal("ORG", context.Organization?.Code);
        Assert.Contains(context.Organizations, o => o.Code == "ORG" && o.Access == OrganizationAccess.Member);

        // The administrator works in the first organization (a member there) and uses the platform's powers in the fund.
        Assert.Equal(OrganizationAccess.Member, (await admin.RefreshContextAsync()).Organization?.Access);
        var fund = await admin.GetAsync<ODC.Modules.Identity.Auth.Queries.GetAuthContext.AuthContextResponseDto>("/o/FUND/api/v1/auth/context");
        Assert.Equal("FUND", fund.Organization?.Code);
        Assert.Equal(OrganizationAccess.Platform, fund.Organization?.Access);
        Assert.Contains(fund.Organizations, o => o.Code == "ORG" && o.Access == OrganizationAccess.Member);
    }

    [Fact]
    public async Task A_signer_from_another_organization_finds_the_document_on_the_home_page_and_in_the_notifications()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        var id = await DocumentRegistry.SubmitAsync(engineer, "Спільний план заходів", "План", fundHead.Context!.User!.Id);

        // At home (the fund) the head sees what waits in the first organization.
        var home = await fundHead.GetAsync<DashboardSummaryDto>("/api/v1/dashboard");
        Assert.Contains(home.Awaiting, d => d.Document.Id == id && d.OrganizationCode == "ORG");

        // The figure says which organization holds it, so its card leads there.
        Assert.True(Assert.Single(home.Organizations, static o => o.OrganizationCode == "ORG").AwaitingMyDecision >= 1);
        Assert.Contains(home.Organizations, static o => o.OrganizationCode == "FUND");
        Assert.Equal(home.AwaitingMyDecision, home.Organizations.Sum(static o => o.AwaitingMyDecision));

        var notifications = await fundHead.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?UnreadOnly=true");
        var notification = Assert.Single(notifications.Items, n => n.EntityId == id);
        Assert.Equal("ORG", notification.OrganizationCode);
        var unread = await fundHead.GetAsync<UnreadCountResponseDto>("/api/v1/notifications/unread-count");
        Assert.True(unread.Count >= 1);

        // The guest's organizations now include the first one, where it is read.
        var context = await fundHead.RefreshContextAsync();
        Assert.Contains(context.Organizations, o => o.Code == "ORG" && o.Access == OrganizationAccess.Guest);
        using var read = await fundHead.PutAsync($"/o/ORG/api/v1/notifications/{notification.Id}/read", null);
        Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
        var after = await fundHead.GetAsync<PagedResult<NotificationDto>>("/api/v1/notifications?UnreadOnly=true");
        Assert.DoesNotContain(after.Items, n => n.Id == notification.Id);
    }

    [Fact]
    public async Task A_chat_with_a_person_of_another_organization_is_in_both_lists()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundEmployee = await NewFundEmployeeAsync();
        var chat = await engineer.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(fundEmployee.Context!.User!.Id));
        using var sent = await engineer.SendFormAsync(HttpMethod.Post, $"/api/v1/chats/{chat.Id}/messages", [("ClientId", Guid.NewGuid().ToString()), ("Body", "<p>Вітаю!</p>")]);
        await ApiClient.ExpectAsync(sent, HttpStatusCode.OK, HttpStatusCode.Created);

        var theirs = await fundEmployee.GetAsync<List<ChatSummaryDto>>("/api/v1/chats");
        var summary = Assert.Single(theirs, c => c.Id == chat.Id);
        Assert.Equal("ORG", summary.OrganizationCode);
        Assert.True(summary.UnreadCount >= 1);
        Assert.Contains(await engineer.GetAsync<List<ChatSummaryDto>>("/api/v1/chats"), c => c.Id == chat.Id && c.OrganizationCode == "ORG");
    }

    [Fact]
    public async Task People_of_other_organizations_are_found_as_signers_and_chat_partners()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        var fundHeadId = fundHead.Context!.User!.Id;

        var signers = await engineer.GetAsync<List<UserLookupItemDto>>($"/api/v1/documents/signers?term={Uri.EscapeDataString(Demo.FundHead)}");
        var signer = Assert.Single(signers, p => p.Id == fundHeadId);
        Assert.False(string.IsNullOrEmpty(signer.Position));

        var people = await engineer.GetAsync<List<UserLookupItemDto>>($"/api/v1/chats/people?term={Uri.EscapeDataString(Demo.FundHead)}");
        Assert.Contains(people, p => p.Id == fundHeadId);
    }

    [Fact]
    public async Task People_of_other_organizations_are_found_only_by_their_whole_address_which_is_not_shown()
    {
        // The fund's HR manager takes no part in the first organization (people who do are found there by name).
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHr = await app.Accounts.SignInAsync(Demo.FundHr);
        var fundHrId = fundHr.Context!.User!.Id;

        // A part of the address or the name finds nobody of another organization: their staff cannot be listed.
        Assert.DoesNotContain(await engineer.GetAsync<List<UserLookupItemDto>>("/api/v1/chats/people?term=hr.fund"), p => p.Id == fundHrId);
        Assert.DoesNotContain(await engineer.GetAsync<List<UserLookupItemDto>>("/api/v1/documents/signers?term=hr.fund%40odc"), p => p.Id == fundHrId);

        var found = await engineer.GetAsync<List<UserLookupItemDto>>($"/api/v1/chats/people?term={Uri.EscapeDataString(Demo.FundHr)}");
        Assert.Equal(string.Empty, Assert.Single(found, p => p.Id == fundHrId).Email);
    }

    [Fact]
    public async Task A_person_without_a_part_in_an_organization_reaches_nothing_of_it()
    {
        // The fund's HR manager signs nothing and chats with nobody of the first organization.
        using var fundHr = await app.Accounts.SignInAsync(Demo.FundHr);

        foreach (var path in new[] { "/o/ORG/api/v1/documents", "/o/ORG/api/v1/chats", "/o/ORG/api/v1/chats/people?term=engineer%40odc.local" })
        {
            using var response = await fundHr.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_guest_lets_nobody_of_another_organization_in()
    {
        // The engineer lets the fund's project coordinator into a chat of the first organization: a guest there.
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundEmployee = await NewFundEmployeeAsync();
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        await engineer.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(fundEmployee.Context!.User!.Id));

        // The guest neither finds nor brings in a third person of another organization.
        var found = await fundEmployee.GetAsync<List<UserLookupItemDto>>($"/o/ORG/api/v1/chats/people?term={Uri.EscapeDataString(Demo.FundHead)}");
        Assert.DoesNotContain(found, p => p.Id == fundHead.Context!.User!.Id);
        using var group = await fundEmployee.PostAsync("/o/ORG/api/v1/chats", new CreateGroupChatRequestDto("Фонд", [fundHead.Context!.User!.Id]));
        Assert.Equal(HttpStatusCode.BadRequest, group.StatusCode);
        using var direct = await fundEmployee.PostAsync("/o/ORG/api/v1/chats/direct", new OpenDirectChatRequestDto(fundHead.Context.User.Id));
        Assert.Equal(HttpStatusCode.BadRequest, direct.StatusCode);
    }

    [Fact]
    public async Task A_guest_finds_only_the_people_of_their_chats_or_one_person_by_the_whole_address()
    {
        // Review R7-N02 (and R2-T03): a guest admitted for one chat must not walk the organization's directory through
        // the people picker; they find the people of their chats by any part, anyone else only by the whole address.
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundEmployee = await NewFundEmployeeAsync();
        await engineer.PostAsync<ChatIdResponseDto>("/api/v1/chats/direct", new OpenDirectChatRequestDto(fundEmployee.Context!.User!.Id));
        var engineerId = engineer.Context!.User!.Id;

        // A member of the organization finds its head of finance by a part of the address.
        var headOfFinance = Assert.Single(await engineer.GetAsync<List<UserLookupItemDto>>("/api/v1/chats/people?term=head.fin"), p => p.Id != engineerId).Id;

        var byPart = await fundEmployee.GetAsync<List<UserLookupItemDto>>("/o/ORG/api/v1/chats/people?term=odc");
        Assert.Contains(byPart, p => p.Id == engineerId);
        Assert.DoesNotContain(byPart, p => p.Id == headOfFinance);
        Assert.Empty(await fundEmployee.GetAsync<List<UserLookupItemDto>>("/o/ORG/api/v1/chats/people?term=head.fin"));

        var whole = await fundEmployee.GetAsync<List<UserLookupItemDto>>($"/o/ORG/api/v1/chats/people?term={Uri.EscapeDataString(Demo.HeadOfFinance)}");
        Assert.Equal([headOfFinance], whole.Select(static p => p.Id));

        // The identifier alone of somebody they share no chat with is answered like nobody's, and so is an address that
        // goes with nobody (S7-01): the whole address the picker asked for is what lets a guest write.
        foreach (var body in new[] { new OpenDirectChatRequestDto(headOfFinance), new OpenDirectChatRequestDto(Guid.NewGuid(), Demo.HeadOfFinance) })
        {
            using var refused = await fundEmployee.PostAsync("/o/ORG/api/v1/chats/direct", body);
            await ApiClient.ExpectAsync(refused, HttpStatusCode.BadRequest);
        }

        var begun = await fundEmployee.PostAsync<ChatIdResponseDto>("/o/ORG/api/v1/chats/direct", new OpenDirectChatRequestDto(headOfFinance, Demo.HeadOfFinance));
        Assert.NotEqual(Guid.Empty, begun.Id);
    }

    [Fact]
    public async Task What_a_platform_administrator_does_in_another_organization_is_audited_in_both_trails()
    {
        using var admin = await app.Accounts.AdminAsync();
        var fund = (await admin.GetAsync<JsonElement>("/o/FUND/api/v1/organization-units")).EnumerateArray().First();
        var types = await admin.GetAsync<JsonElement>("/api/v1/unit-types");
        var division = (types.ValueKind == JsonValueKind.Array ? types : types.GetProperty("items")).EnumerateArray().First(t => !t.GetProperty("isOrganization").GetBoolean());
        var code = $"FUND-A{Random.Shared.Next(100, 999)}";

        using var created = await admin.PostAsync(
            "/o/FUND/api/v1/organization-units",
            new { code, name = "Відділ аудиту", shortName = (string?)null, typeId = division.GetProperty("id").GetGuid(), parentId = fund.GetProperty("id").GetGuid(), sortOrder = 9, isActive = true });
        await ApiClient.ExpectAsync(created, HttpStatusCode.Created);

        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?Search={Uri.EscapeDataString(code)}&PageSize=20");
        Assert.Contains(trail.Items, e => e.OrganizationCode == "FUND" && e.Details!.Contains(code, StringComparison.Ordinal));
        Assert.Contains(trail.Items, e => e.OrganizationCode == null && e.Details!.StartsWith("[FUND]", StringComparison.Ordinal));

        // Both entries carry what the action changed: the new unit after the save, nothing before it.
        foreach (var entry in trail.Items)
        {
            var unit = Assert.Single(entry.Changes, static c => c.Entity == "OrganizationUnit" && c.State == AuditChangeState.Added);
            Assert.Null(unit.Before);
            Assert.Equal(code, unit.After!["Code"]);
            Assert.Equal("Відділ аудиту", unit.After["Name"]);
        }
    }

    [Fact]
    public async Task The_log_shows_who_acted_and_whose_data_changed_with_their_place_of_work()
    {
        // The first sign-in of an account connects its authenticator, and everything it saves stands under that action; only a
        // later one leaves a change without a name of its own, whichever tests ran before.
        (await app.Accounts.SignInAsync(Demo.Engineer)).Dispose();
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var admin = await app.Accounts.AdminAsync();

        // The sign-in of the engineer: the save before the session existed stands under the engineer too.
        var name = engineer.Context!.User!.FullName;
        var trail = await admin.GetAsync<PagedResult<AuditEntryDto>>($"/api/v1/audit-entries?trail=platform&Search={Uri.EscapeDataString(name)}&PageSize=100");
        var changed = trail.Items.First(static e => e.Action == "data.changed");
        Assert.Equal(engineer.Context.User.Id, changed.UserId);
        Assert.Equal(name, changed.Person!.FullName);
        Assert.Matches("^Провідний інженер.*, .+ · .+$", changed.Person.Workplace);
        var account = Assert.Single(changed.Changes, static c => c.Entity == "User");
        Assert.Equal(changed.Person, account.Person);

        // Nothing a sign-in saved is left without its person.
        var data = await admin.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?trail=platform&Action=data.&PageSize=100");
        Assert.DoesNotContain(data.Items, static e => e.UserId is null && e.IpAddress is not null);
    }

    [Fact]
    public async Task An_organizations_auditor_reads_only_its_own_trail()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var title = $"Наказ для аудиту {Random.Shared.Next(1000, 9999)}";
        await DocumentRegistry.SubmitAsync(director, title, "Текст", director.Context!.User!.Id);

        var own = await director.GetAsync<PagedResult<AuditEntryDto>>("/api/v1/audit-entries?PageSize=100");
        var submitted = own.Items.First(e => e.Details?.Contains(title, StringComparison.Ordinal) == true);

        // The person stands with the position here; the organization would only repeat itself.
        Assert.StartsWith("Генеральний директор, ", submitted.Person!.Workplace, StringComparison.Ordinal);
        Assert.DoesNotContain(" · ", submitted.Person.Workplace, StringComparison.Ordinal);
        Assert.DoesNotContain(own.Items, e => e.OrganizationCode is not null && e.OrganizationCode != "ORG");

        using var platform = await director.GetAsync("/api/v1/audit-entries?trail=platform");
        Assert.Equal(HttpStatusCode.NotFound, platform.StatusCode);
        using var fund = await director.GetAsync("/api/v1/audit-entries?trail=FUND");
        Assert.Equal(HttpStatusCode.NotFound, fund.StatusCode);
    }

    /// <summary>
    /// A new employee of the fund: whoever these tests let into the first organization stays a guest there, and other tests
    /// of the run expect the demo employee to be a stranger in it.
    /// </summary>
    /// <returns>The employee's client.</returns>
    private async Task<ApiClient> NewFundEmployeeAsync()
    {
        using var admin = await app.Accounts.AdminAsync();
        var email = $"fund.guest.{Guid.NewGuid():N}"[..24] + "@odc.local";
        await UserAdministration.CreateUserAsync(admin, email, "FUND", SystemRoles.Employee, "FUND");
        await app.Mailbox.WaitForAsync(email);
        return await app.Accounts.ActivateAsync(email, "Guest-Of-The-Fund-Pass-42");
    }
}
