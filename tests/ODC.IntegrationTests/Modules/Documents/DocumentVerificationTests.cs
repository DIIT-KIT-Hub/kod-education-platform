using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Verification.Dtos;
using ODC.Modules.Documents.Documents.Verification.Options;
using ODC.Modules.Documents.Documents.Verification.Queries.GetDocumentVerification;
using ODC.Modules.Documents.Documents.Verification.Queries.VerifyDocument;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The public verification of a document over HTTP: anybody with the code of a copy reads its few facts, whatever leads
/// nowhere answers one and the same, and one address asks a limited number of times.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DocumentVerificationTests(OdcApplication app)
{
    /// <summary>
    /// The title of the document, which no public answer holds.
    /// </summary>
    private const string Title = "Наказ, назву якого не видно";

    /// <summary>
    /// A code nobody has.
    /// </summary>
    private const string Unknown = "0123-4567-89AB-CDEF-GHJK-MNPQ-RSTV-WXYZ";

    [Fact]
    public async Task A_visitor_verifies_a_copy_until_its_code_is_revoked()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var id = await SignedAsync(engineer, director);

        var protocol = await director.GetAsync<DocumentVerificationDto>($"/api/v1/documents/{id}/verification");
        Assert.Equal(SignatureCheck.Server, Assert.Single(protocol.Signatures).Check);

        using (var missing = await engineer.GetAsync($"/api/v1/documents/{id}/verification-code/qr"))
        {
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }

        var code = await engineer.PostAsync<DocumentVerificationCodeDto>($"/api/v1/documents/{id}/verification-code", null);
        using (var image = await director.GetAsync($"/api/v1/documents/{id}/verification-code/qr"))
        {
            Assert.Equal("image/png", image.Content.Headers.ContentType?.MediaType);
            Assert.True(image.Headers.CacheControl is { NoStore: true, Private: true });
        }

        using var visitor = app.CreateApiClient();
        var address = $"/api/v1/verification/{code.Address![(code.Address!.LastIndexOf('/') + 1)..]}";
        using (var answer = await visitor.GetAsync(address))
        {
            var text = await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            var facts = JsonSerializer.Deserialize<VerifiedDocumentDto>(text, ApiClient.Json);
            Assert.Equal((VerifiedDocumentState.Signed, protocol.RegistrationNumber, protocol.File.Sha256), (facts?.State, facts?.RegistrationNumber, facts?.FileSha256));
            Assert.True(Assert.Single(facts!.Signatures).VerifiedByServer);

            using var parsed = JsonDocument.Parse(text);
            string[] names = ["organizationName", "registrationNumber", "registeredAt", "typeName", "state", "fileSha256", "fileSize", "signatures", "annulledSignatures", "annexes", "mainDocumentNumber", "isImported", "importedSignatures", "annulledAt"];
            Assert.Equal(names.Order(StringComparer.Ordinal), parsed.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));
            string[] signature = ["signerName", "role", "signedAt", "certificateIssuer", "certificateSerialNumber", "level", "verifiedByServer"];
            Assert.Equal(signature.Order(StringComparer.Ordinal), parsed.RootElement.GetProperty("signatures")[0].EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));
            Assert.False(answer.Headers.Contains("Set-Cookie"));
        }

        using (var revoked = await engineer.DeleteAsync($"/api/v1/documents/{id}/verification-code"))
        {
            await ApiClient.ExpectAsync(revoked, HttpStatusCode.NoContent);
        }

        Assert.Equal(await RefusalAsync(visitor, $"/api/v1/verification/ORG-{Unknown}"), await RefusalAsync(visitor, address));
    }

    [Theory]
    [InlineData("sheet.pdf", "signatures-")]
    [InlineData("protocol.pdf", "protocol-")]
    public async Task The_printed_sheets_are_shown_or_downloaded_and_never_kept(string sheet, string name)
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var id = await SignedAsync(engineer, director);

        foreach (var (query, disposition) in new[] { (string.Empty, "attachment"), ("?inline=true", "inline") })
        {
            using var answer = await director.GetAsync($"/api/v1/documents/{id}/{sheet}{query}");
            await ApiClient.ExpectAsync(answer, HttpStatusCode.OK);
            Assert.Equal("application/pdf", answer.Content.Headers.ContentType?.MediaType);
            Assert.Equal(disposition, answer.Content.Headers.ContentDisposition?.DispositionType);
            Assert.StartsWith(name, answer.Content.Headers.ContentDisposition?.FileName?.Trim('"'), StringComparison.Ordinal);
            Assert.True(answer.Headers.CacheControl?.NoStore);
            var bytes = await answer.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
            Assert.Equal("%PDF-"u8.ToArray(), bytes[..5]);
        }

        using var elsewhere = await director.GetAsync($"/api/v1/documents/{Guid.NewGuid()}/{sheet}");
        Assert.Equal(HttpStatusCode.NotFound, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Whatever_leads_nowhere_answers_the_same()
    {
        using var visitor = app.CreateApiClient();
        var expected = await RefusalAsync(visitor, $"/api/v1/verification/ORG-{Unknown}");

        foreach (var code in new[] { $"FUND-{Unknown}", $"NOBODY-{Unknown}", Unknown, "ORG", "something" })
        {
            Assert.Equal(expected, await RefusalAsync(visitor, $"/api/v1/verification/{code}"));
        }
    }

    [Fact]
    public async Task One_address_asks_a_limited_number_of_times()
    {
        using var visitor = app.CreateApiClient();
        var limit = app.Services.GetRequiredService<IOptions<VerificationRateLimitOptions>>().Value.DocumentVerifications;
        for (var attempt = 0; attempt < limit; attempt++)
        {
            await RefusalAsync(visitor, $"/api/v1/verification/ORG-{Unknown}");
        }

        using var refused = await visitor.GetAsync($"/api/v1/verification/ORG-{Unknown}");
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal("too_many_requests", await ApiClient.ProblemCodeAsync(refused));
        Assert.NotNull(refused.Headers.RetryAfter);

        using var other = app.CreateApiClient();
        await RefusalAsync(other, $"/api/v1/verification/ORG-{Unknown}");
    }

    /// <summary>
    /// Asks for a code that leads nowhere.
    /// </summary>
    /// <param name="visitor">The visitor.</param>
    /// <param name="path">The address.</param>
    /// <returns>What the answer says: its title, code and detail.</returns>
    private static async Task<(string? Title, string? Code, string? Detail)> RefusalAsync(ApiClient visitor, string path)
    {
        using var response = await visitor.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var code = problem.RootElement.GetProperty("code").GetString();
        Assert.Equal("verification_not_found", code);
        return (problem.RootElement.GetProperty("title").GetString(), code, problem.RootElement.GetProperty("detail").GetString());
    }

    /// <summary>
    /// Registers a document and signs it with a qualified key of the test authority.
    /// </summary>
    /// <param name="author">The author.</param>
    /// <param name="signer">The signer (the director).</param>
    /// <returns>The document.</returns>
    private async Task<Guid> SignedAsync(ApiClient author, ApiClient signer)
    {
        const string text = "Наказ із кодом перевірки";
        var id = await DocumentRegistry.SubmitAsync(author, Title, text, signer.Context!.User!.Id);
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person("Шевченко", "Олександр Іванович", "1234567899"), now.AddDays(-1), now.AddYears(1));
        await TaxNumbers.ConfirmAsync(signer, key, now);
        using var response = await signer.SendFormAsync(
            HttpMethod.Post,
            $"/api/v1/documents/{id}/signatures",
            [
                ("Format", nameof(SignatureFormat.CAdES)),
                ("Packaging", nameof(SignaturePackaging.Detached)),
                ("Level", "BES"),
                ("KeyMedia", nameof(KeyMediaType.File)),
            ],
            new UploadedFile("Signature", "document.txt.p7s", TestAuthority.Sign(key, Encoding.UTF8.GetBytes(text), now), "application/octet-stream"));
        await ApiClient.ExpectAsync(response, HttpStatusCode.Created);
        return id;
    }
}
