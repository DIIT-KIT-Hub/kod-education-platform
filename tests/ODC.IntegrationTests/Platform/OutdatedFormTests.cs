using System.Net;
using System.Text.Json;
using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Structure.UnitTypes.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// A form left open never writes a former state back (review R11-E01): the answer an editor is filled from tells the revision,
/// the change names it, and a change from another one is 409 <c>concurrency</c> with nothing changed. One change is the whole
/// way of every editor through HTTP; what moves a revision is tested in the modules.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class OutdatedFormTests(OdcApplication app)
{
    /// <summary>
    /// Gets the editors: their collection, the address their form is filled from (<c>{id}</c> of one, else a list) and the
    /// field that is changed.
    /// </summary>
    public static TheoryData<string, string, string> Editors => new()
    {
        { "roles", "roles/{id}", "name" },
        { "users", "users/{id}", "lastName" },
        { "unit-types", "unit-types/{id}", "name" },
        { "organization-units", "organization-units/{id}", "name" },
        { "case-files", "case-files/{id}", "title" },
        { "counterparties", "counterparties/{id}", "name" },
        { "deal-rooms", "deal-rooms/{id}", "name" },
        { "letterheads", "letterheads", "name" },
        { "document-types", "document-types/all", "name" },
        { "registration-journals", "registration-journals", "name" },
        { "saved-routes", "saved-routes", "name" },
        { "signer-groups", "signer-groups", "name" },
        { "integrations/webhooks", "integrations/webhooks", "name" },
        { "sign-in-providers", "sign-in-providers", "name" },
    };

    /// <summary>
    /// Saves a form, then a second one opened before that save, then the second one opened again.
    /// </summary>
    /// <param name="collection">The collection the editor belongs to.</param>
    /// <param name="source">The address the form is filled from.</param>
    /// <param name="field">The field that is changed.</param>
    /// <returns>A task.</returns>
    [Theory]
    [MemberData(nameof(Editors))]
    public async Task A_change_from_an_outdated_form_is_refused_and_changes_nothing(string collection, string source, string field)
    {
        using var admin = await app.Accounts.AdminAsync();
        var body = await BodyAsync(admin, collection);
        var id = (await admin.PostAsync<CreatedIdDto>($"/api/v1/{collection}", body)).Id;
        var opened = await RevisionAsync(admin, source, id);

        // Without the revision it is no change of a form.
        using (var nameless = await admin.PutAsync($"/api/v1/{collection}/{id}", body))
        {
            Assert.Equal(HttpStatusCode.BadRequest, nameless.StatusCode);
            Assert.Equal("validation", await ApiClient.ProblemCodeAsync(nameless));
        }

        var first = $"Перша {Guid.NewGuid():N}";
        await ApiClient.ExpectAsync(await ChangeAsync(first, opened), HttpStatusCode.NoContent);

        var second = $"Друга {Guid.NewGuid():N}";
        using (var refused = await ChangeAsync(second, opened))
        {
            Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
            Assert.Equal("concurrency", await ApiClient.ProblemCodeAsync(refused));
        }

        Assert.Equal(first, (await ReadAsync(admin, source, id)).GetProperty(field).GetString());

        await ApiClient.ExpectAsync(await ChangeAsync(second, await RevisionAsync(admin, source, id)), HttpStatusCode.NoContent);
        Assert.Equal(second, (await ReadAsync(admin, source, id)).GetProperty(field).GetString());
        if (collection == "sign-in-providers")
        {
            // The limit of ten serves every test of the host.
            await ApiClient.ExpectAsync(await admin.DeleteAsync($"/api/v1/{collection}/{id}"), HttpStatusCode.NoContent);
        }

        Task<HttpResponseMessage> ChangeAsync(string value, string revision)
            => admin.PutAsync($"/api/v1/{collection}/{id}", new Dictionary<string, object?>(body, StringComparer.Ordinal) { [field] = value, ["revision"] = revision });
    }

    /// <summary>
    /// A change of nothing but a list of the form — the rows of another table — makes the form opened before it outdated too
    /// (review R1-F04).
    /// </summary>
    /// <param name="collection">The collection the editor belongs to, which is also the address its form is filled from.</param>
    /// <returns>A task.</returns>
    [Theory]
    [InlineData("registration-journals")]
    [InlineData("saved-routes")]
    [InlineData("signer-groups")]
    [InlineData("sign-in-providers")]
    public async Task A_change_of_a_list_alone_makes_an_open_form_outdated(string collection)
    {
        using var admin = await app.Accounts.AdminAsync();
        var body = await BodyAsync(admin, collection);
        var id = (await admin.PostAsync<CreatedIdDto>($"/api/v1/{collection}", body)).Id;
        var opened = await RevisionAsync(admin, collection, id);
        using var clerk = await app.Accounts.SignInAsync(Demo.Clerk);
        var other = clerk.Context!.User!.Id;
        var (field, list) = collection switch
        {
            "registration-journals" => ("unitIds", (object)new[] { (await admin.GetAsync<List<UnitOptionDto>>("/api/v1/users/units")).Single(static u => u.Code == "ORG").Id }),
            "saved-routes" => ("stages", new[] { new { participants = new[] { new { userId = other, role = "Acknowledge" } } } }),
            "signer-groups" => ("memberIds", new[] { other }),
            _ => ("domains", new[] { $"{Guid.NewGuid():N}.example.com" }),
        };

        await ApiClient.ExpectAsync(await ChangeAsync(field, list), HttpStatusCode.NoContent);

        using var refused = await ChangeAsync("name", $"Друга {Guid.NewGuid():N}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("concurrency", await ApiClient.ProblemCodeAsync(refused));
        if (collection == "sign-in-providers")
        {
            // The limit of ten serves every test of the host.
            await ApiClient.ExpectAsync(await admin.DeleteAsync($"/api/v1/{collection}/{id}"), HttpStatusCode.NoContent);
        }

        Task<HttpResponseMessage> ChangeAsync(string changed, object value)
            => admin.PutAsync($"/api/v1/{collection}/{id}", new Dictionary<string, object?>(body, StringComparer.Ordinal) { [changed] = value, ["revision"] = opened });
    }

    /// <summary>
    /// Reads what a form is filled from.
    /// </summary>
    /// <param name="client">The administrator.</param>
    /// <param name="source">The address.</param>
    /// <param name="id">The record.</param>
    /// <returns>Its values as the form gets them.</returns>
    private static async Task<JsonElement> ReadAsync(ApiClient client, string source, Guid id)
    {
        var answer = await client.GetAsync<JsonElement>($"/api/v1/{source.Replace("{id}", id.ToString(), StringComparison.Ordinal)}");
        if (source.Contains("{id}", StringComparison.Ordinal))
        {
            return answer;
        }

        var items = answer.ValueKind == JsonValueKind.Array ? answer : answer.GetProperty("items");
        return items.EnumerateArray().Single(item => item.GetProperty("id").GetGuid() == id);
    }

    /// <summary>
    /// Reads the revision a form is opened with.
    /// </summary>
    /// <param name="client">The administrator.</param>
    /// <param name="source">The address.</param>
    /// <param name="id">The record.</param>
    /// <returns>The revision.</returns>
    private static async Task<string> RevisionAsync(ApiClient client, string source, Guid id) => (await ReadAsync(client, source, id)).GetProperty("revision").GetString()!;

    /// <summary>
    /// A record of a collection as its form sends it.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <param name="collection">The collection.</param>
    /// <returns>The body.</returns>
    private static async Task<Dictionary<string, object?>> BodyAsync(ApiClient admin, string collection)
    {
        var mark = $"{Guid.NewGuid():N}"[..10];
        var code = $"E{mark}";
        var name = $"Запис {mark}";
        var me = admin.Context!.User!.Id;
        var unit = (await admin.GetAsync<List<UnitOptionDto>>("/api/v1/users/units")).Single(static u => u.Code == "ORG").Id;
        return collection switch
        {
            "roles" => new() { ["code"] = code, ["name"] = name, ["permissions"] = new[] { "documents.view" }, ["isLeadership"] = false },
            "users" => new()
            {
                ["email"] = $"form.{mark}@odc.local",
                ["lastName"] = name,
                ["firstName"] = "Форма",
                ["positions"] = new[] { new { unitId = unit, roleId = await EmployeeAsync(admin), title = "Працівник", isPrimary = true } },
                ["grantedPermissions"] = Array.Empty<string>(),
                ["deniedPermissions"] = Array.Empty<string>(),
            },
            "unit-types" => new() { ["code"] = code, ["name"] = name, ["isOrganization"] = false, ["sortOrder"] = 900 },
            "organization-units" => new() { ["code"] = code, ["name"] = name, ["typeId"] = await UnitTypeAsync(admin), ["parentId"] = unit, ["sortOrder"] = 900, ["isActive"] = true },
            "case-files" => new() { ["year"] = 2026, ["index"] = code, ["title"] = name, ["organizationUnitId"] = unit, ["retentionKind"] = "Years", ["retentionYears"] = 5 },
            "counterparties" => new() { ["kind"] = "Individual", ["name"] = name },
            "deal-rooms" => new() { ["name"] = name, ["counterpartyIds"] = Array.Empty<Guid>() },
            "letterheads" => new() { ["name"] = name, ["kind"] = "General", ["layout"] = "Centered", ["isActive"] = true, ["usesDocumentUnit"] = false },
            "document-types" => new()
            {
                ["code"] = code,
                ["name"] = name,
                ["sortOrder"] = 900,
                ["isActive"] = true,
                ["hasOwnNumbers"] = false,
                ["isContract"] = false,
                ["requiresSignedResolutions"] = false,
            },
            "registration-journals" => new() { ["code"] = code, ["name"] = name, ["flow"] = "Internal", ["isActive"] = true },
            "saved-routes" => new() { ["name"] = name, ["isShared"] = false, ["stages"] = new[] { new { participants = new[] { new { userId = me, role = "Sign" } } } } },
            "signer-groups" => new() { ["name"] = name, ["memberIds"] = new[] { me } },
            "integrations/webhooks" => new() { ["name"] = name, ["url"] = "https://hooks.example.test/odc", ["events"] = new[] { "document.signed" }, ["isActive"] = false },
            _ => new() { ["name"] = name, ["issuer"] = "https://login.example.com", ["clientId"] = code, ["clientSecret"] = "secret", ["domains"] = new[] { $"{mark}.example.com" }, ["isEnabled"] = false },
        };
    }

    /// <summary>
    /// Finds the role of an employee.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <returns>The role.</returns>
    private static async Task<Guid> EmployeeAsync(ApiClient admin)
        => (await admin.GetAsync<List<RoleOptionDto>>("/api/v1/users/roles")).Single(static r => r.Code == SystemRoles.Employee).Id;

    /// <summary>
    /// Finds a type of units that are no organizations.
    /// </summary>
    /// <param name="admin">The administrator.</param>
    /// <returns>The type.</returns>
    private static async Task<Guid> UnitTypeAsync(ApiClient admin)
        => (await admin.GetAsync<List<UnitTypeItemDto>>("/api/v1/unit-types")).First(static t => !t.IsOrganization).Id;
}
