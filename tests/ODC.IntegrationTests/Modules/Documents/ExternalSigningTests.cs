using System.Net;
using System.Text;
using System.Text.Json;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The signing without an account over HTTP: the code of the letter, the key, the document and the signature, all in a
/// browser that never signed in; and what that browser reaches besides.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ExternalSigningTests(OdcApplication app)
{
    /// <summary>
    /// The beginning of the addresses.
    /// </summary>
    private const string Root = "/api/v1/external-signing";

    /// <summary>
    /// The text of the document.
    /// </summary>
    private const string Text = "Договір постачання № 7";

    [Fact]
    public async Task An_invited_person_signs_with_their_key_alone()
    {
        var number = TaxNumbers.Next();
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person("Партнер", "Павло", number), now.AddDays(-1), now.AddYears(1));
        using var second = app.Authority.Issue(TestAuthority.Person("Партнер", "Павло", number), now.AddDays(-1), now.AddYears(1));
        using var stranger = app.Authority.Issue(TestAuthority.Person("Чужий", "Іван", TaxNumbers.Next()), now.AddDays(-1), now.AddYears(1));
        using var author = await app.Accounts.SignInAsync(Demo.Engineer);
        var email = $"partner-{Guid.NewGuid():N}@example.com";
        var id = await InvitedSigners.SubmitAsync(author, "Таємна назва договору", Text, email, number);
        var code = await CodeAsync(email);

        using var browser = app.CreateApiClient();
        using (var wrong = await SendAsync(browser, HttpMethod.Post, "/code", new { code = code[..^1] + (code[^1] == '0' ? '1' : '0') }))
        {
            await ExpectAsync(wrong, HttpStatusCode.NotFound, "invitation_unavailable");
        }

        using (var entered = await SendAsync(browser, HttpMethod.Post, "/code", new { code }))
        {
            await ApiClient.ExpectAsync(entered, HttpStatusCode.NoContent);
        }

        // Whoever holds the code alone learns the organization, nothing of the document.
        var session = await browser.Http.GetStringAsync($"{Root}/session", TestContext.Current.CancellationToken);
        Assert.Contains("\"Identification\"", session, StringComparison.Ordinal);
        Assert.DoesNotContain("Таємна", session, StringComparison.Ordinal);
        using (var early = await SendAsync(browser, HttpMethod.Get, "/document"))
        {
            await ExpectAsync(early, HttpStatusCode.Forbidden, "external_identification_required");
        }

        using (var refused = await IdentifyAsync(browser, stranger))
        {
            await ExpectAsync(refused, HttpStatusCode.BadRequest, "external_key_mismatch");
        }

        using (var proven = await IdentifyAsync(browser, key))
        {
            await ApiClient.ExpectAsync(proven, HttpStatusCode.NoContent);
        }

        using (var shown = await SendAsync(browser, HttpMethod.Get, "/document"))
        {
            Assert.Equal("Таємна назва договору", (await ApiClient.ReadAsync<JsonElement>(shown)).GetProperty("title").GetString());
        }

        using var file = await SendAsync(browser, HttpMethod.Get, "/document/file");
        var bytes = await file.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Text, Encoding.UTF8.GetString(bytes));
        using (var turn = await SendAsync(browser, HttpMethod.Post, "/document/signing-session"))
        {
            await ApiClient.ExpectAsync(turn, HttpStatusCode.OK);
        }

        // Another certificate of the same person is not the one they proved who they are with.
        using (var other = await SignAsync(browser, TestAuthority.Sign(second, bytes, app.Clock.GetUtcNow())))
        {
            await ExpectAsync(other, HttpStatusCode.BadRequest, "certificate_other_person");
        }

        using (var signed = await SignAsync(browser, TestAuthority.Sign(key, bytes, app.Clock.GetUtcNow())))
        {
            await ApiClient.ExpectAsync(signed, HttpStatusCode.Created);
        }

        Assert.Equal("Signed", (await author.GetAsync<JsonElement>($"/api/v1/documents/{id}")).GetProperty("status").GetString());
        using var result = await SendAsync(browser, HttpMethod.Get, "/document/signed-file");
        await ApiClient.ExpectAsync(result, HttpStatusCode.OK);
        using var again = await SignAsync(browser, TestAuthority.Sign(key, bytes, app.Clock.GetUtcNow()));
        await ApiClient.ExpectAsync(again, HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task The_visit_opens_nothing_of_the_cabinet_and_a_revocation_ends_it()
    {
        using var author = await app.Accounts.SignInAsync(Demo.Engineer);
        var email = $"partner-{Guid.NewGuid():N}@example.com";
        var id = await InvitedSigners.SubmitAsync(author, "Договір", Text, email, TaxNumbers.Next());
        var code = await CodeAsync(email);
        using var browser = app.CreateApiClient();
        using (var entered = await SendAsync(browser, HttpMethod.Post, "/code", new { code }))
        {
            await ApiClient.ExpectAsync(entered, HttpStatusCode.NoContent);
        }

        foreach (var path in new[] { $"/api/v1/documents/{id}", $"/api/v1/documents/{id}/file", "/api/v1/documents", "/api/v1/eusign/certificates", "/api/v1/profile", "/o/ORG/api/v1/documents" })
        {
            using var response = await browser.Http.GetAsync(new Uri(path, UriKind.Relative), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }

        // The language of the page is the browser's: it changes with the token of an anonymous visitor, needs nothing of the
        // invitation, and the visit goes on.
        await browser.RefreshContextAsync();
        await ApiClient.ExpectAsync(await browser.PostAsync("/api/v1/auth/language", new { language = "en" }), HttpStatusCode.NoContent);
        Assert.Equal("en", (await browser.RefreshContextAsync()).Language);
        Assert.Contains("\"Identification\"", await browser.Http.GetStringAsync($"{Root}/session", TestContext.Current.CancellationToken), StringComparison.Ordinal);

        // Nor does a sign-in of the cabinet in the same browser open what an invitation opens.
        using (var member = await author.GetAsync($"{Root}/document"))
        {
            await ExpectAsync(member, HttpStatusCode.Unauthorized, "invitation_unavailable");
        }

        var invitation = (await InvitedSigners.InvitationAsync(author, id)).GetProperty("id").GetGuid();
        using (var revoked = await author.DeleteAsync($"/api/v1/documents/{id}/external-invitations/{invitation}"))
        {
            await ApiClient.ExpectAsync(revoked, HttpStatusCode.NoContent);
        }

        using var ended = await SendAsync(browser, HttpMethod.Post, "/challenge");
        await ExpectAsync(ended, HttpStatusCode.Unauthorized, "invitation_unavailable");
        using var dead = await SendAsync(browser, HttpMethod.Post, "/code", new { code });
        await ExpectAsync(dead, HttpStatusCode.NotFound, "invitation_unavailable");
    }

    /// <summary>
    /// Holds an answer to its status and code.
    /// </summary>
    /// <param name="response">The answer.</param>
    /// <param name="status">The status.</param>
    /// <param name="code">The code of the problem.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        await ApiClient.ExpectAsync(response, status);
        Assert.Equal(code, await ApiClient.ProblemCodeAsync(response));
    }

    /// <summary>
    /// Sends a request of the public page, with the antiforgery token of its own session.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="method">The method.</param>
    /// <param name="path">The address under the root.</param>
    /// <param name="body">The body: a form, an object for JSON, or nothing.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> SendAsync(ApiClient browser, HttpMethod method, string path, object? body = null)
    {
        using var request = new HttpRequestMessage(method, Root + path);
        request.Content = body as HttpContent ?? (body is null ? null : JsonContent.Create(body, options: ApiClient.Json));
        if (method != HttpMethod.Get)
        {
            using var session = await browser.Http.GetAsync(new Uri($"{Root}/session", UriKind.Relative), TestContext.Current.CancellationToken);
            request.Headers.Add("X-CSRF-TOKEN", (await ApiClient.ReadAsync<JsonElement>(session)).GetProperty("requestToken").GetString());
        }

        return await browser.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Sends a signature of the document.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>The answer.</returns>
    private static async Task<HttpResponseMessage> SignAsync(ApiClient browser, byte[] signature)
    {
        using var form = new MultipartFormDataContent
        {
            { new StringContent(nameof(SignatureFormat.CAdES)), "Format" },
            { new StringContent(nameof(SignaturePackaging.Detached)), "Packaging" },
            { new StringContent("BES"), "Level" },
            { new StringContent(nameof(KeyMediaType.File)), "KeyMedia" },
            { TestFiles.Part(signature, "application/pkcs7-signature"), "signature", "contract.txt.p7s" },
        };
        return await SendAsync(browser, HttpMethod.Post, "/document/signatures", form);
    }

    /// <summary>
    /// The code of the letter to an address.
    /// </summary>
    /// <param name="email">The address.</param>
    /// <returns>The code.</returns>
    private async Task<string> CodeAsync(string email)
    {
        var text = (await app.Mailbox.WaitForAsync(email)).TextBody ?? string.Empty;
        return text[(text.IndexOf("/sign#", StringComparison.Ordinal) + "/sign#".Length)..].Split('\n')[0].Trim();
    }

    /// <summary>
    /// Signs a new statement with a key and sends it.
    /// </summary>
    /// <param name="browser">The browser.</param>
    /// <param name="key">The key with its certificate.</param>
    /// <returns>The answer.</returns>
    private async Task<HttpResponseMessage> IdentifyAsync(ApiClient browser, System.Security.Cryptography.X509Certificates.X509Certificate2 key)
    {
        using var issued = await SendAsync(browser, HttpMethod.Post, "/challenge");
        var statement = await ApiClient.ReadAsync<JsonElement>(issued);
        var signature = TestAuthority.SignEnveloped(key, Convert.FromBase64String(statement.GetProperty("data").GetString()!), app.Clock.GetUtcNow());
        return await SendAsync(browser, HttpMethod.Post, "/identification", new { challenge = statement.GetProperty("challenge").GetString(), signature = Convert.ToBase64String(signature) });
    }
}
