using System.Net;
using System.Text.Json;
using ODC.Modules.Identity.Profile.Dtos;
using ODC.Modules.Organizations.Maintenance.Commands.ChangeMaintenance;
using ODC.Modules.Organizations.Maintenance.Commands.ScheduleMaintenance;
using ODC.Modules.Organizations.Maintenance.Queries.GetMaintenanceStatus;
using ODC.Modules.Organizations.Maintenance.Queries.ListMaintenanceWindows;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Organizations;

/// <summary>
/// The maintenance of the whole cabinet through the real host: what is refused while it is read-only and while it is closed,
/// what answers all the same, the administrator's bypass, and that its end opens everything again. Every test ends its
/// maintenance: the others share the cabinet.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class MaintenanceTests(OdcApplication app)
{
    /// <summary>
    /// The state of the maintenance.
    /// </summary>
    private const string StatusPath = "/api/v1/maintenance";

    /// <summary>
    /// The windows.
    /// </summary>
    private const string WindowsPath = "/api/v1/maintenance/windows";

    /// <summary>
    /// The administrator's bypass.
    /// </summary>
    private const string BypassPath = "/api/v1/maintenance/bypass";

    [Fact]
    public async Task A_read_only_cabinet_refuses_changes_but_the_administrators_who_took_the_bypass()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var member = await app.Accounts.SignInAsync(Demo.Engineer);
        var id = await BeginAsync(admin, MaintenanceMode.ReadOnly);
        try
        {
            using (var refused = await ChangeSomethingAsync(member))
            {
                await ExpectRefusalAsync(refused, "maintenance_read_only", id);
            }

            await ExpectAsync(member.GetAsync("/api/v1/documents"), HttpStatusCode.OK);

            // Whoever is not signed in learns why.
            using var visitor = app.CreateApiClient();
            var told = await visitor.GetAsync<MaintenanceStatusDto>(StatusPath);
            Assert.Equal((MaintenancePhase.ReadOnly, id, "Оновлюємо кабінет"), (told.Phase, told.Window?.Id, told.Window?.Message));
            Assert.Equal((false, false), (told.CanManage, told.Bypass));

            // The administrator is refused like everybody until they take the bypass, which is theirs alone.
            await ExpectAsync(ChangeSomethingAsync(admin), HttpStatusCode.ServiceUnavailable);
            await ExpectAsync(member.PutAsync(BypassPath, null), HttpStatusCode.Forbidden);
            await ExpectAsync(admin.PutAsync(BypassPath, null), HttpStatusCode.NoContent);
            await ExpectAsync(ChangeSomethingAsync(admin), HttpStatusCode.NoContent);
            await ExpectAsync(ChangeSomethingAsync(member), HttpStatusCode.ServiceUnavailable);
            var working = await admin.GetAsync<MaintenanceStatusDto>(StatusPath);
            Assert.Equal((true, true), (working.CanManage, working.Bypass));

            await ExpectAsync(admin.DeleteAsync(BypassPath), HttpStatusCode.NoContent);
            Assert.False((await admin.GetAsync<MaintenanceStatusDto>(StatusPath)).Bypass);
            await ExpectAsync(ChangeSomethingAsync(admin), HttpStatusCode.ServiceUnavailable);
        }
        finally
        {
            await EndAsync(admin, id);
        }

        await ExpectAsync(ChangeSomethingAsync(member), HttpStatusCode.NoContent);
        Assert.Equal(MaintenancePhase.None, (await member.GetAsync<MaintenanceStatusDto>(StatusPath)).Phase);
    }

    [Fact]
    public async Task A_closed_cabinet_answers_only_its_health_its_state_and_the_sign_in()
    {
        using var admin = await app.Accounts.AdminAsync();
        using var member = await app.Accounts.SignInAsync(Demo.Engineer);
        var id = await BeginAsync(admin, MaintenanceMode.ReadOnly);
        try
        {
            var window = Assert.Single((await admin.GetAsync<PagedResult<MaintenanceWindowDto>>(WindowsPath)).Items, static w => w.IsOpen);
            Assert.Equal(id, window.Id);
            var full = new ChangeMaintenanceDto(MaintenanceMode.Full, null, app.Clock.GetUtcNow().AddHours(1), null, false, null, null, window.Revision);
            await ExpectAsync(admin.PutAsync($"{WindowsPath}/{id}", full), HttpStatusCode.NoContent);
            using (var stale = await admin.PutAsync($"{WindowsPath}/{id}", full))
            {
                Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
                Assert.Equal("concurrency", await ApiClient.ProblemCodeAsync(stale));
            }

            using (var refused = await member.GetAsync("/api/v1/documents"))
            {
                await ExpectRefusalAsync(refused, "maintenance", id);
            }

            using var visitor = app.CreateApiClient();
            await ExpectAsync(visitor.GetAsync("/health/live"), HttpStatusCode.OK);
            await ExpectAsync(visitor.GetAsync("/health/ready"), HttpStatusCode.OK);
            Assert.Equal(MaintenancePhase.Full, (await visitor.GetAsync<MaintenanceStatusDto>(StatusPath)).Phase);

            // Another administrator's browser signs in and may end it.
            using var elsewhere = await app.Accounts.AdminAsync();
            Assert.True((await elsewhere.GetAsync<MaintenanceStatusDto>(StatusPath)).CanManage);
        }
        finally
        {
            await EndAsync(admin, id);
        }

        await ExpectAsync(member.GetAsync("/api/v1/documents"), HttpStatusCode.OK);
        using var again = await admin.PostAsync($"{WindowsPath}/{id}/end", null);
        Assert.Equal("maintenance_ended", await ApiClient.ProblemCodeAsync(again));
    }

    [Fact]
    public async Task Only_a_platform_administrator_sees_and_plans_the_windows()
    {
        using var visitor = app.CreateApiClient();
        await ExpectAsync(visitor.GetAsync(WindowsPath), HttpStatusCode.Unauthorized);
        using var member = await app.Accounts.SignInAsync(Demo.Engineer);
        await ExpectAsync(member.GetAsync(WindowsPath), HttpStatusCode.Forbidden);
        await ExpectAsync(member.GetAsync($"{StatusPath}/limits"), HttpStatusCode.Forbidden);
        await ExpectAsync(member.PostAsync(WindowsPath, Request(MaintenanceMode.Full)), HttpStatusCode.Forbidden);

        using var admin = await app.Accounts.AdminAsync();
        using var empty = await admin.PostAsync(WindowsPath, new MaintenanceRequestDto(null, null, null, null, false, null, null));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal("validation", await ApiClient.ProblemCodeAsync(empty));
        using var idle = await admin.PutAsync(BypassPath, null);
        Assert.Equal(HttpStatusCode.Conflict, idle.StatusCode);
        Assert.Equal("maintenance_not_active", await ApiClient.ProblemCodeAsync(idle));
    }

    /// <summary>
    /// Expects a status of an answer and lets the answer go.
    /// </summary>
    /// <param name="request">The request under way.</param>
    /// <param name="expected">The status.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectAsync(Task<HttpResponseMessage> request, HttpStatusCode expected)
    {
        using var response = await request;
        await ApiClient.ExpectAsync(response, expected);
    }

    /// <summary>
    /// Expects the refusal of a maintenance: 503, when to come back, and the maintenance itself.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="code">The error code.</param>
    /// <param name="window">The window.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectRefusalAsync(HttpResponseMessage response, string code, Guid window)
    {
        await ApiClient.ExpectAsync(response, HttpStatusCode.ServiceUnavailable);
        Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        Assert.Equal(window, problem.RootElement.GetProperty("maintenance").GetProperty("window").GetProperty("id").GetGuid());
    }

    /// <summary>
    /// Makes an ordinary change every signed-in person may make: their colours, back to the cabinet's own.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <returns>The answer.</returns>
    private static Task<HttpResponseMessage> ChangeSomethingAsync(ApiClient client) => client.PutAsync("/api/v1/profile/colors", new InterfaceColorsDto(null, null));

    /// <summary>
    /// Ends a maintenance.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <param name="id">The window.</param>
    /// <returns>A task.</returns>
    private static Task EndAsync(ApiClient admin, Guid id) => ExpectAsync(admin.PostAsync($"{WindowsPath}/{id}/end", null), HttpStatusCode.NoContent);

    /// <summary>
    /// Begins a maintenance now; the sign-in a moment ago is the fresh confirmation it needs.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <param name="mode">What it closes.</param>
    /// <returns>The window.</returns>
    private async Task<Guid> BeginAsync(ApiClient admin, MaintenanceMode mode)
        => (await admin.PostAsync<CreatedIdDto>(WindowsPath, Request(mode))).Id;

    /// <summary>
    /// A maintenance of an hour from now on.
    /// </summary>
    /// <param name="mode">What it closes.</param>
    /// <returns>The body.</returns>
    private MaintenanceRequestDto Request(MaintenanceMode mode)
        => new(mode, null, app.Clock.GetUtcNow().AddHours(1), null, false, "Оновлюємо кабінет", null);
}
