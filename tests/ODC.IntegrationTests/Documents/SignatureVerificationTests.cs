using System.Globalization;
using System.Net;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ODC.IntegrationTests.Clients;
using ODC.IntegrationTests.Hosting;
using ODC.Web.Features.Documents;
using ODC.Web.Features.Documents.Domain;

namespace ODC.IntegrationTests.Documents;

/// <summary>
/// The server checks every signature it receives (review C1): the certificate and the time come from the signature, the
/// certificate must chain to a qualified provider (here the test CA the host trusts), belong to the signer and sign the
/// registered bytes. A signature it cannot verify is refused while <c>Signing:Iit:Required</c> is on.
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
        var id = await DocumentTests.CreateAsync(engineer, "Наказ про КЕП", Text, director.Context!.User!.Id);
        var bytes = Encoding.UTF8.GetBytes(Text);
        var now = app.Clock.GetUtcNow();

        // A certificate with every qualified extension but issued by nobody the cabinet trusts.
        using var forgedKey = TestAuthority.SelfSigned(TestAuthority.Person("Шевченко", "Олександр Іванович"), now.AddDays(-1), now.AddYears(1));
        Assert.Equal("certificate_untrusted", await RefusalAsync(director, id, Sign(forgedKey, bytes, now)));

        // A qualified key of another person.
        using var otherKey = app.Authority.Issue(TestAuthority.Person("Бондаренко", "Андрій Сергійович"), now.AddDays(-1), now.AddYears(1));
        Assert.Equal("certificate_other_person", await RefusalAsync(director, id, Sign(otherKey, bytes, now)));

        // The director's own key over other bytes.
        using var key = app.Authority.Issue(TestAuthority.Person("Шевченко", "Олександр Іванович"), now.AddDays(-1), now.AddYears(1), rsa: true);
        Assert.Equal("signature_document_mismatch", await RefusalAsync(director, id, Sign(key, Encoding.UTF8.GetBytes("Інший текст"), now)));

        // XAdES cannot be verified by the server here (no IIT library): refused, not stored as browser-checked.
        var xml = $"<ds:Signature xmlns:ds=\"http://www.w3.org/2000/09/xmldsig#\"><ds:KeyInfo><ds:X509Data><ds:X509Certificate>{Convert.ToBase64String(key.RawData)}</ds:X509Certificate></ds:X509Data></ds:KeyInfo></ds:Signature>";
        using (var xades = await UploadAsync(director, id, Encoding.UTF8.GetBytes(xml), SignatureFormat.XAdES))
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, xades.StatusCode);
            Assert.Equal("signature_unverifiable", await ApiClient.ProblemCodeAsync(xades));
        }

        using (var accepted = await UploadAsync(director, id, Sign(key, bytes, now), SignatureFormat.CAdES))
        {
            Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        }

        var details = await engineer.GetAsync<DocumentDetails>($"/api/v1/documents/{id}");
        var signature = Assert.Single(details.Signatures);
        Assert.Equal(SignatureCheck.Server, signature.Check);
        Assert.Equal(key.SerialNumber, signature.Certificate.SerialNumber, ignoreCase: true);
        Assert.Equal("Шевченко Олександр Іванович", signature.Certificate.SubjectFullName);
        Assert.Equal(DocumentStatus.Signed, details.Status);
    }

    /// <summary>
    /// Makes a detached CAdES signature with a signing time.
    /// </summary>
    /// <param name="certificate">The certificate with its key.</param>
    /// <param name="data">The signed bytes.</param>
    /// <param name="at">The signing time.</param>
    /// <returns>The signature.</returns>
    private static byte[] Sign(X509Certificate2 certificate, byte[] data, DateTimeOffset at)
    {
        var cms = new SignedCms(new ContentInfo(data), detached: true);
        var signer = new CmsSigner(SubjectIdentifierType.IssuerAndSerialNumber, certificate) { IncludeOption = X509IncludeOption.EndCertOnly };
        signer.SignedAttributes.Add(new Pkcs9SigningTime(at.UtcDateTime));
        cms.ComputeSignature(signer);
        return cms.Encode();
    }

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
                ("Level", "B-B"),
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
