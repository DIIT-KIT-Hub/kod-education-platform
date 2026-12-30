using System.Net;
using System.Text.Json;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// The annotations of the modules' request contracts hold at the edge of the API: a request that breaks one answers 400
/// <c>validation</c> naming the field, whatever module its endpoint lives in, JSON body or form alike. (They were checked for
/// the host's own endpoints only, which have none: a search by a blank taxpayer number listed everyone.)
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class RequestContractTests(OdcApplication app)
{
    [Fact]
    public async Task A_broken_contract_of_every_module_answers_400_with_the_field()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var nowhere = Guid.NewGuid();

        // People: a JSON body.
        await RefusedAsync(await director.PostAsync("/api/v1/users/searches", new { taxNumber = " " }), "Поле «РНОКПП» є обов'язковим.");
        await RefusedAsync(await director.PostAsync("/api/v1/users/searches", new { page = 1 }), "Поле «РНОКПП» є обов'язковим.");

        // Documents: a body and a form. The contract is checked before the document is looked up.
        await RefusedAsync(await director.PostAsync($"/api/v1/documents/{nowhere}/rejections", new { reason = new string('a', 1001) }), "Поле «Причина відмови» не може бути довшим за 1000 символів.");
        await RefusedAsync(
            await director.SendFormAsync(HttpMethod.Post, "/api/v1/documents", [("title", new string('a', 301)), ("organizationUnitId", nowhere.ToString())], UploadedFile.Text("file", "a.txt", "a")),
            "Поле «Назва» не може бути довшим за 300 символів.");

        // Communication: a list, a nullable value type and a form.
        await RefusedAsync(await director.PostAsync($"/api/v1/chats/{nowhere}/forward", new { sourceChatId = nowhere, messageIds = Array.Empty<Guid>() }), "Кількість елементів у полі «Повідомлення» не може бути меншою за 1.");
        await RefusedAsync(await director.PutAsync($"/api/v1/tickets/{nowhere}/status", new { }), "Поле «Статус» є обов'язковим.");
        await RefusedAsync(await director.SendFormAsync(HttpMethod.Post, "/api/v1/tickets", [("priority", "Normal"), ("subject", "a"), ("description", "b")]), "Поле «Категорія» є обов'язковим.");

        // Identity: a signed-in person's profile and a visitor's activation.
        await RefusedAsync(await director.SendJsonAsync(HttpMethod.Patch, "/api/v1/profile", new { phoneNumber = "подзвоніть" }), "Некоректний номер телефону.");
        using var visitor = app.CreateApiClient();
        await RefusedAsync(await visitor.PostAsync("/api/v1/auth/activation", new { email = string.Empty }), "Поле «Електронна пошта» є обов'язковим.");
    }

    /// <summary>
    /// An enum or a flag left out of a request answers 400 naming it (review R4-A02); it used to arrive as its first value:
    /// an order, a withdrawn document, a blocked account.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_choice_left_out_of_a_request_is_refused_never_taken_for_the_first_one()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var hr = await app.Accounts.SignInAsync(Demo.Hr);
        using var admin = await app.Accounts.AdminAsync();
        var nowhere = Guid.NewGuid();
        (string Name, string Value)[] document = [("Title", "а"), ("OrganizationUnitId", nowhere.ToString())];

        await RefusedAsync(
            await director.SendFormAsync(HttpMethod.Post, "/api/v1/documents", document, UploadedFile.Text("file", "a.txt", "a")),
            "Поле «Вид документа» є обов'язковим.");
        await RefusedAsync(
            await director.SendFormAsync(HttpMethod.Put, $"/api/v1/documents/{nowhere}", [.. document, ("Revision", "1"), ("TypeId", nowhere.ToString()), ("Stages[0].Participants[0].UserId", nowhere.ToString())], UploadedFile.Text("file", "a.txt", "a")),
            "Поле «Роль учасника» є обов'язковим.");
        await RefusedAsync(await director.PutAsync($"/api/v1/documents/{nowhere}/status", new { }), "Поле «Статус» є обов'язковим.");
        await RefusedAsync(await admin.PostAsync("/api/v1/news", new { title = "а", summary = "б", body = "<p>в</p>", publish = false }), "Поле «Категорія» є обов'язковим.");
        await RefusedAsync(await hr.PutAsync($"/api/v1/users/{nowhere}/status", new { }), "Поле «Статус» є обов'язковим.");
        await RefusedAsync(
            await admin.PutAsync($"/api/v1/organization-units/{nowhere}", new { code = "A", name = "а", typeId = nowhere, sortOrder = 0, revision = "1" }),
            "Поле «Статус» є обов'язковим.");
        await RefusedAsync(await hr.PostAsync("/api/v1/user-exports", new { taxNumber = "1234567899" }), "Поле «Формат файлу» є обов'язковим.");
    }

    /// <summary>
    /// A change that leaves a flag out is refused before anything is looked up, never carried out with the flag switched off
    /// or on (review R4-B03), whether the body is JSON or a form.
    /// </summary>
    /// <returns>A task.</returns>
    [Fact]
    public async Task A_flag_left_out_of_a_change_is_refused_never_switched()
    {
        using var admin = await app.Accounts.AdminAsync();
        var nowhere = Guid.NewGuid();

        await RefusedAsync(
            await admin.PutAsync($"/api/v1/news/{nowhere}", new { title = "а", summary = "б", body = "<p>в</p>", category = "feature", isPinned = false, allowComments = true }),
            "Поле «Опублікувати» є обов'язковим.");
        await RefusedAsync(
            await admin.PutAsync($"/api/v1/news/{nowhere}", new { title = "а", summary = "б", body = "<p>в</p>", category = "feature", isPinned = false, publish = true }),
            "Поле «Дозволити коментарі» є обов'язковим.");
        await RefusedAsync(
            await admin.PutAsync($"/api/v1/documents/{nowhere}/contract", new { subject = "Послуги", prolongation = "None", amount = 100 }),
            "Поле «ПДВ» є обов'язковим.");
        await RefusedAsync(
            await admin.PutAsync($"/api/v1/letterheads/{nowhere}", new { name = "Бланк", kind = "General", layout = "Centered", usesDocumentUnit = false, revision = "1" }),
            "Поле «Статус» є обов'язковим.");
        await RefusedAsync(
            await admin.SendFormAsync(HttpMethod.Put, $"/api/v1/document-templates/{nowhere}", [("name", "Шаблон")]),
            "Поле «Статус» є обов'язковим.");
    }

    [Fact]
    public async Task The_antiforgery_token_is_asked_for_before_the_contract()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        using var response = await director.SendJsonAsync(HttpMethod.Post, "/api/v1/users/searches", new { taxNumber = " " }, antiforgery: false);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("antiforgery", await ApiClient.ProblemCodeAsync(response));
    }

    /// <summary>
    /// Checks that an answer refuses a request by its contract.
    /// </summary>
    /// <param name="response">The answer (disposed here).</param>
    /// <param name="message">The message.</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response, string message)
    {
        using (response)
        {
            await ApiClient.ExpectAsync(response, HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal("validation", problem.RootElement.GetProperty("code").GetString());
            Assert.Equal(message, problem.RootElement.GetProperty("detail").GetString());
        }
    }
}
