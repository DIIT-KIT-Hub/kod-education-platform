using System.Net;
using System.Text;
using System.Text.Json;

namespace ODC.IntegrationTests.Platform;

/// <summary>
/// How the API reads a request: what it cannot read answers 400 <c>bad_request</c> in the language of the person, a value left
/// out stays left out, and a filter keeps its meaning whatever else the address names. The rules hold for every endpoint of the modules.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class RequestBindingTests(OdcApplication app)
{
    [Theory]
    [InlineData("{")]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("""{"email":5}""")]
    public async Task A_body_that_cannot_be_read_answers_400(string body)
    {
        using var visitor = app.CreateApiClient();
        await visitor.RefreshContextAsync();

        await RefusedAsync(await visitor.SendAsync(HttpMethod.Post, "/api/v1/auth/login", Json(body)));
    }

    [Theory]
    [InlineData("/api/v1/documents?Page=abc")]
    [InlineData("/api/v1/documents?Status=Nonsense")]
    [InlineData("/api/v1/documents?SignedThisMonth=maybe")]
    [InlineData("/api/v1/chats/00000000-0000-0000-0000-000000000001/messages?limit=many")]
    public async Task A_query_value_that_cannot_be_read_answers_400(string address)
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        await RefusedAsync(await director.GetAsync(address));
    }

    [Fact]
    public async Task A_choice_nobody_knows_in_an_address_answers_400()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        await RefusedAsync(await director.PostAsync($"/api/v1/chats/{Guid.NewGuid()}/messages/{Guid.NewGuid()}/reactions/Nonsense", null));
        await RefusedAsync(await director.PostAsync($"/api/v1/chats/{Guid.NewGuid()}/messages/{Guid.NewGuid()}/reactions/99", null));
    }

    [Fact]
    public async Task Filters_are_read_whatever_else_the_address_names()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        // "query" is the name of the parameter in the code: it must not become a prefix of the filters.
        foreach (var other in (string[])[string.Empty, "&query=1", "&query.PageSize=50", "&filter=x"])
        {
            using var documents = JsonDocument.Parse(await ReadAsync(await director.GetAsync("/api/v1/documents?pageSize=3" + other)));
            Assert.Equal(3, documents.RootElement.GetProperty("pageSize").GetInt32());
        }
    }

    [Fact]
    public async Task A_form_without_its_file_answers_400()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        // A document may be written in the cabinet, so its own form needs no file; an annex is always a file.
        await RefusedAsync(await director.SendFormAsync(HttpMethod.Post, $"/api/v1/documents/{Guid.NewGuid()}/annexes", [("Title", "а")]));
    }

    [Fact]
    public async Task A_form_value_that_cannot_be_read_answers_400()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        await RefusedAsync(await director.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "а"), ("TypeId", "Nonsense"), ("OrganizationUnitId", Guid.NewGuid().ToString())],
            UploadedFile.Text("file", "a.txt", "a")));
    }

    [Fact]
    public async Task A_body_that_may_be_left_out_may_be_left_out()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        using var response = await director.SendAsync(HttpMethod.Post, "/api/v1/profile/email/code");

        Assert.NotEqual("bad_request", await ApiClient.ProblemCodeAsync(response));
        Assert.Contains(response.StatusCode, (HttpStatusCode[])[HttpStatusCode.OK, HttpStatusCode.Conflict]);
    }

    [Fact]
    public async Task An_empty_text_reaches_the_rules_as_it_was_sent()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        // An empty description is an empty one, and the rule of the subject answers, not a failure on a missing text.
        using var response = await director.SendFormAsync(HttpMethod.Post, "/api/v1/tickets", [("Category", "Other"), ("Priority", "Normal"), ("Subject", string.Empty), ("Description", "опис")]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("validation", await ApiClient.ProblemCodeAsync(response));
    }

    [Fact]
    public async Task A_request_of_another_media_type_is_refused()
    {
        using var visitor = app.CreateApiClient();
        await visitor.RefreshContextAsync();

        using var response = await visitor.SendAsync(HttpMethod.Post, "/api/v1/auth/login", new StringContent("hello", Encoding.UTF8, "text/plain"));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.Equal("unsupported_media_type", await ApiClient.ProblemCodeAsync(response));
    }

    /// <summary>
    /// A JSON body as it is.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The content.</returns>
    private static StringContent Json(string text) => new(text, Encoding.UTF8, "application/json");

    /// <summary>
    /// Reads an answer that must be 200.
    /// </summary>
    /// <param name="response">The answer (disposed here).</param>
    /// <returns>The body.</returns>
    private static async Task<string> ReadAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await ApiClient.ExpectAsync(response, HttpStatusCode.OK);
            return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        }
    }

    /// <summary>
    /// Checks that a request was refused as one that cannot be read.
    /// </summary>
    /// <param name="response">The answer (disposed here).</param>
    /// <returns>A task.</returns>
    private static async Task RefusedAsync(HttpResponseMessage response)
    {
        using (response)
        {
            await ApiClient.ExpectAsync(response, HttpStatusCode.BadRequest);
            using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
            Assert.Equal("bad_request", problem.RootElement.GetProperty("code").GetString());
            Assert.Equal("Запит некоректний. Оновіть сторінку та спробуйте ще раз.", problem.RootElement.GetProperty("detail").GetString());
        }
    }
}
