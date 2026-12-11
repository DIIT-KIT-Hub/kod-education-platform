using System.Globalization;
using System.Net;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Signing.Commands.ConfirmTaxNumber;
using ODC.Modules.Documents.Signing.Commands.IssueTaxNumberChallenge;
using ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;
using ODC.Modules.Identity.Profile.Queries.GetProfile;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The server checks every signature it receives (review C1): the certificate and the time come from the signature, the
/// certificate must chain to a qualified provider (here the test CA the host trusts), belong to the signer and sign the
/// registered bytes. A signature it cannot verify is always refused.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SignatureVerificationTests(OdcApplication app)
{
    /// <summary>
    /// The text of the documents.
    /// </summary>
    private const string Text = "Наказ про перевірку підпису";

    [Fact]
    public async Task A_forged_or_foreign_signature_is_refused_and_a_qualified_one_is_kept_as_checked_by_the_server()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var id = await DocumentRegistry.SubmitAsync(engineer, "Наказ про КЕП", Text, director.Context!.User!.Id);
        var bytes = Encoding.UTF8.GetBytes(Text);
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person("Шевченко", "Олександр Іванович", "1234567899"), now.AddDays(-1), now.AddYears(1), rsa: true);
        await TaxNumbers.ConfirmAsync(director, key, now);

        // A certificate with every qualified extension but issued by nobody the cabinet trusts.
        using var forgedKey = TestAuthority.SelfSigned(TestAuthority.Person("Шевченко", "Олександр Іванович", "1234567899"), now.AddDays(-1), now.AddYears(1));
        Assert.Equal("certificate_untrusted", await RefusalAsync(director, id, Sign(forgedKey, bytes, now)));

        // A qualified key of another person.
        using var otherKey = app.Authority.Issue(TestAuthority.Person("Бондаренко", "Андрій Сергійович", "3000022229"), now.AddDays(-1), now.AddYears(1));
        Assert.Equal("certificate_other_person", await RefusalAsync(director, id, Sign(otherKey, bytes, now)));

        // The director's own key over other bytes.
        Assert.Equal("signature_document_mismatch", await RefusalAsync(director, id, Sign(key, Encoding.UTF8.GetBytes("Інший текст"), now)));

        // The route asks for CAdES: a signature in another format is refused before anything is verified.
        var xml = $"<ds:Signature xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\"><ds:KeyInfo><ds:X509Data><ds:X509Certificate>{Convert.ToBase64String(key.RawData)}</ds:X509Certificate></ds:X509Data></ds:KeyInfo></ds:Signature>";
        using (var xades = await UploadAsync(director, id, Encoding.UTF8.GetBytes(xml), SignatureFormat.XAdES))
        {
            Assert.Equal(HttpStatusCode.BadRequest, xades.StatusCode);
        }

        using (var accepted = await UploadAsync(director, id, Sign(key, bytes, now), SignatureFormat.CAdES))
        {
            Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        }

        var details = await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}");
        var signature = Assert.Single(details.Signatures);
        Assert.Equal(SignatureCheck.Server, signature.Check);
        Assert.Equal(key.SerialNumber, signature.Certificate.SerialNumber, ignoreCase: true);
        Assert.Equal("Шевченко Олександр Іванович", signature.Certificate.SubjectFullName);
        Assert.Equal(DocumentStatus.Signed, details.Status);
    }

    [Fact]
    public async Task A_platform_administrator_enters_their_own_number_and_binds_it_with_a_signature_of_the_challenge()
    {
        // Review R2-V01: the number is bound to the account only by a signature of the cabinet's challenge (the account,
        // the number and a one-time code) made with a key carrying it; the profile shows the state.
        using var admin = await app.Accounts.AdminAsync();
        var number = FreshTaxNumber();
        using (var entered = await admin.PutAsync("/api/v1/profile/tax-number", new UpdateProfileTaxNumberRequestDto(number)))
        {
            await ApiClient.ExpectAsync(entered, HttpStatusCode.NoContent);
        }

        var profile = await admin.GetAsync<ProfileDto>("/api/v1/profile");
        Assert.Equal((number, false, true), (profile.TaxNumber, profile.TaxNumberConfirmed, profile.CanEditTaxNumber));

        var challenge = await admin.PostAsync<TaxNumberChallengeDto>("/api/v1/signing/tax-number/challenge", null);
        Assert.False(challenge.Confirmed);
        var data = Convert.FromBase64String(challenge.Data!);
        Assert.Contains(number, Encoding.UTF8.GetString(data), StringComparison.Ordinal);
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person("Адміністратор", "Кабінету", number), now.AddDays(-1), now.AddYears(1));

        // A detached signature, another text or a changed challenge confirm nothing.
        Assert.Equal("signature_document_mismatch", await ConfirmationRefusalAsync(admin, challenge.Challenge!, TestAuthority.Sign(key, data, now)));
        Assert.Equal("signature_document_mismatch", await ConfirmationRefusalAsync(admin, challenge.Challenge!, TestAuthority.SignEnveloped(key, Encoding.UTF8.GetBytes(Text), now)));
        Assert.Equal("tax_number_challenge_invalid", await ConfirmationRefusalAsync(admin, challenge.Challenge![..^4] + "AAAA", TestAuthority.SignEnveloped(key, data, now)));
        Assert.False((await admin.GetAsync<ProfileDto>("/api/v1/profile")).TaxNumberConfirmed);

        using (var confirmed = await admin.PostAsync("/api/v1/signing/tax-number/confirmation", new ConfirmTaxNumberRequestDto(challenge.Challenge!, Convert.ToBase64String(TestAuthority.SignEnveloped(key, data, now)))))
        {
            await ApiClient.ExpectAsync(confirmed, HttpStatusCode.NoContent);
        }

        Assert.True((await admin.GetAsync<ProfileDto>("/api/v1/profile")).TaxNumberConfirmed);
        Assert.True((await admin.PostAsync<TaxNumberChallengeDto>("/api/v1/signing/tax-number/challenge", null)).Confirmed);

        // An employee enters no number of their own.
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        Assert.False((await engineer.GetAsync<ProfileDto>("/api/v1/profile")).CanEditTaxNumber);
        using var refused = await engineer.PutAsync("/api/v1/profile/tax-number", new UpdateProfileTaxNumberRequestDto(FreshTaxNumber()));
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    /// <summary>
    /// A valid taxpayer number nobody in the run has (its check digit computed as <c>TaxNumber</c> checks it).
    /// </summary>
    /// <returns>The number.</returns>
    private static string FreshTaxNumber()
    {
        int[] weights = [-1, 5, 7, 9, 4, 6, 10, 5, 7];
        var digits = Random.Shared.Next(500_000_000, 999_999_999).ToString("D9", CultureInfo.InvariantCulture);
        var sum = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            sum += weights[i] * (digits[i] - '0');
        }

        return digits + ((((sum % 11) + 11) % 11) % 10).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Sends a confirmation of a number the server must refuse and returns the refusal's code.
    /// </summary>
    /// <param name="person">The person's client.</param>
    /// <param name="challenge">The challenge.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>The problem code.</returns>
    private static async Task<string?> ConfirmationRefusalAsync(ApiClient person, string challenge, byte[] signature)
    {
        using var response = await person.PostAsync("/api/v1/signing/tax-number/confirmation", new ConfirmTaxNumberRequestDto(challenge, Convert.ToBase64String(signature)));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await ApiClient.ProblemCodeAsync(response);
    }

    /// <summary>
    /// Makes a detached CAdES signature with a signing time.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="at">The signing time.</param>
    /// <returns>The signature.</returns>
    private static byte[] Sign(X509Certificate2 certificate, byte[] data, DateTimeOffset at) => TestAuthority.Sign(certificate, data, at);

    /// <summary>
    /// Uploads a signature of a document.
    /// </summary>
    /// <param name="signer">The signer's client.</param>
    /// <param name="id">The document.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="format">The format.</param>
    /// <returns>The response.</returns>
    private static Task<HttpResponseMessage> UploadAsync(ApiClient signer, Guid id, byte[] signature, SignatureFormat format)
        => signer.SendFormAsync(
            HttpMethod.Post,
            $"/api/v1/documents/{id}/signatures",
            [
                ("Format", format.ToString()),
                ("Packaging", nameof(SignaturePackaging.Detached)),
                ("Level", format == SignatureFormat.XAdES ? "B-B" : "BES"),
                ("KeyMedia", nameof(KeyMediaType.File)),
            ],
            new UploadedFile("Signature", format == SignatureFormat.XAdES ? "document.xml" : "document.txt.p7s", signature, "application/octet-stream"));

    /// <summary>
    /// Uploads a signature the server must refuse and returns the refusal's code.
    /// </summary>
    /// <param name="signer">The signer's client.</param>
    /// <param name="id">The document.</param>
    /// <param name="signature">The signature file.</param>
    /// <returns>The problem code.</returns>
    private static async Task<string?> RefusalAsync(ApiClient signer, Guid id, byte[] signature)
    {
        using var response = await UploadAsync(signer, id, signature, SignatureFormat.CAdES);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        return await ApiClient.ProblemCodeAsync(response);
    }
}
