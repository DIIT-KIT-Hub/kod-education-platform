using System.Net;
using System.Text;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;
using ODC.Modules.Documents.Signing.Queries.ListSignedFiles;
using ODC.Platform.Endpoints;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The file signing tool keeps a copy in the cabinet only of a signature the server verified as its signer's (review
/// R3-T04), and tells the browser its limits before it uploads anything (R6-T02, R5-T05).
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class SignedFileTests(OdcApplication app)
{
    [Fact]
    public async Task A_verified_signature_is_kept_with_its_file_and_one_the_server_cannot_verify_is_refused()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var now = app.Clock.GetUtcNow();
        var text = Encoding.UTF8.GetBytes($"Акт {Guid.NewGuid():N}");
        using var key = app.Authority.Issue(TestAuthority.Person("Коваленко", "Марія Андріївна", "3000055555"), now.AddDays(-1), now.AddYears(1));
        using var otherKey = app.Authority.Issue(TestAuthority.Person("Бондаренко", "Андрій Сергійович", "3000022229"), now.AddDays(-1), now.AddYears(1));
        await TaxNumbers.ConfirmAsync(engineer, key, now);

        var limits = await engineer.GetAsync<SignedFileLimitsDto>("/api/v1/signing/files/limits");
        Assert.Equal(60L * 1024 * 1024, limits.MaxFilesBytes);
        Assert.Equal(64L * 1024 * 1024, limits.MaxSignatureBytes);
        Assert.True(limits.QuotaBytes > limits.UsedBytes);

        // Another person's key and an XML file that is no signature are refused and keep nothing.
        using (var foreign = await SaveAsync(engineer, SignatureFormat.CAdES, TestAuthority.Sign(otherKey, text, now), text))
        {
            Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
            Assert.Equal("certificate_other_person", await ApiClient.ProblemCodeAsync(foreign));
        }

        using (var xades = await SaveAsync(engineer, SignatureFormat.XAdES, Encoding.UTF8.GetBytes("<ds:Signature/>"), text))
        {
            Assert.Equal(HttpStatusCode.BadRequest, xades.StatusCode);
            Assert.Equal("signature_unreadable", await ApiClient.ProblemCodeAsync(xades));
        }

        Assert.Equal(limits.UsedBytes, (await engineer.GetAsync<SignedFileLimitsDto>("/api/v1/signing/files/limits")).UsedBytes);

        using var saved = await SaveAsync(engineer, SignatureFormat.CAdES, TestAuthority.Sign(key, text, now), text);
        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        var id = (await ApiClient.ReadAsync<CreatedIdDto>(saved)).Id;

        var file = (await engineer.GetAsync<SignedFilesDto>("/api/v1/signing/files")).Files.Items.Single(f => f.Id == id);
        Assert.Equal(SignatureCheck.Server, file.Check);
        Assert.Equal("Коваленко Марія Андріївна", file.SignerName);
        Assert.Equal("act.txt", Assert.Single(file.Originals).FileName);
        Assert.True((await engineer.GetAsync<SignedFileLimitsDto>("/api/v1/signing/files/limits")).UsedBytes > limits.UsedBytes);

        using var download = await engineer.GetAsync($"/api/v1/signing/files/{id}/signature");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
    }

    [Fact]
    public async Task A_new_account_whose_number_an_administrator_entered_keeps_nothing_until_its_owner_confirms_it()
    {
        // Review R7-W04: the number an administrator typed is no proof of whose key signs; until the owner signs the
        // cabinet's statement the tool keeps no file of theirs, whatever the signature, and reads none of it.
        using var admin = await app.Accounts.AdminAsync();
        var email = $"unconfirmed.{Guid.NewGuid():N}"[..24] + "@odc.local";
        var number = NewTaxNumber();
        await UserAdministration.CreateUserAsync(admin, email, "ORG", SystemRoles.Employee, "ORG", number);
        await app.Mailbox.WaitForAsync(email);
        using var person = await app.Accounts.ActivateAsync(email, "Unconfirmed-Signer-Pass-42");
        var text = Encoding.UTF8.GetBytes($"Акт {Guid.NewGuid():N}");
        var before = (await person.GetAsync<SignedFileLimitsDto>("/api/v1/signing/files/limits")).UsedBytes;

        using var refused = await SaveAsync(person, SignatureFormat.CAdES, Encoding.UTF8.GetBytes("no signature at all"), text);

        // The number is random: a failure that depends on it must name it (review R7-X04).
        Assert.True(refused.StatusCode == HttpStatusCode.Conflict, $"{(int)refused.StatusCode} for the random number {number}");
        Assert.Equal("tax_number_unconfirmed", await ApiClient.ProblemCodeAsync(refused));
        Assert.Empty((await person.GetAsync<SignedFilesDto>("/api/v1/signing/files")).Files.Items);
        Assert.Equal(before, (await person.GetAsync<SignedFileLimitsDto>("/api/v1/signing/files/limits")).UsedBytes);
    }

    /// <summary>
    /// A valid taxpayer number nobody else in the test database holds (random digits with the check digit).
    /// </summary>
    /// <returns>The number.</returns>
    private static string NewTaxNumber()
    {
        while (true)
        {
            var digits = string.Concat(Enumerable.Range(0, 9).Select(static _ => (char)('0' + System.Security.Cryptography.RandomNumberGenerator.GetInt32(10))));
            for (var check = 0; check < 10; check++)
            {
                if (TaxNumber.IsValid($"{digits}{check}"))
                {
                    return $"{digits}{check}";
                }
            }
        }
    }

    /// <summary>
    /// Keeps a signature of one file with a copy of the file.
    /// </summary>
    /// <param name="client">The signer's client.</param>
    /// <param name="format">The format.</param>
    /// <param name="signature">The signature.</param>
    /// <param name="file">The signed file.</param>
    /// <returns>The response.</returns>
    private static Task<HttpResponseMessage> SaveAsync(ApiClient client, SignatureFormat format, byte[] signature, byte[] file)
        => client.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/signing/files",
            [("Format", format.ToString()), ("Packaging", nameof(SignaturePackaging.Detached)), ("Level", format == SignatureFormat.XAdES ? "B-B" : "BES")],
            new UploadedFile("signature", format == SignatureFormat.XAdES ? "act.xml" : "act.txt.p7s", signature, "application/octet-stream"),
            new UploadedFile("files", "act.txt", file, "text/plain"));
}
