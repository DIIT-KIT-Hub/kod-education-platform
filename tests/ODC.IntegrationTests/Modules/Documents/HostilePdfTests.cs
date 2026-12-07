using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// A hostile PDF sent to the server (review R3-T02): 300 000 nested arrays overflowed the stack of the recursive reader
/// and killed the whole process. Through both ways a PDF signature reaches the server — the signing tool's files and a
/// document's signature — it is now refused with 400 <c>signature_unreadable</c>, and the server goes on answering.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class HostilePdfTests(OdcApplication app)
{
    /// <summary>
    /// How deep the hostile PDF nests its arrays.
    /// </summary>
    private const int Levels = 300_000;

    [Fact]
    public async Task A_deeply_nested_pdf_sent_with_the_signing_tool_is_refused_and_the_server_keeps_running()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var basis = Deep();

        using (var response = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/signing/files",
            [("Format", nameof(SignatureFormat.PAdES)), ("Packaging", nameof(SignaturePackaging.Enveloped)), ("Level", "B-B")],
            new UploadedFile("signature", "order.pdf", Signed(basis), "application/pdf"),
            new UploadedFile("files", "order.pdf", Encoding.Latin1.GetBytes(basis.Text), "application/pdf")))
        {
            await ExpectTooComplexAsync(response);
        }

        // The server is alive and kept nothing.
        using var list = await engineer.GetAsync("/api/v1/signing/files");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.DoesNotContain("order.pdf", await list.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_deeply_nested_pdf_signed_as_a_document_is_refused_and_the_server_keeps_running()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var basis = Deep();
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];
        Guid id;
        using (var created = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [
                ("Title", "Наказ у PDF"),
                ("Kind", nameof(DocumentKind.Memo)),
                ("OrganizationUnitId", unit.Id.ToString()),
                ("SigningMode", nameof(SigningMode.Parallel)),
                ("SignerIds", director.Context!.User!.Id.ToString()),
                ("SignatureFormat", nameof(SignatureFormat.PAdES)),
                ("SignaturePackaging", nameof(SignaturePackaging.Enveloped)),
                ("SignatureLevel", "B-B"),
                ("Submit", bool.TrueString.ToLower(CultureInfo.InvariantCulture)),
            ],
            new UploadedFile("file", "order.pdf", Encoding.Latin1.GetBytes(basis.Text), "application/pdf")))
        {
            id = (await ApiClient.ReadAsync<CreatedIdDto>(created)).Id;
        }

        using (var response = await director.SendFormAsync(
            HttpMethod.Post,
            $"/api/v1/documents/{id}/signatures",
            [
                ("Format", nameof(SignatureFormat.PAdES)),
                ("Packaging", nameof(SignaturePackaging.Enveloped)),
                ("Level", "B-B"),
                ("KeyMedia", nameof(KeyMediaType.File)),
            ],
            new UploadedFile("Signature", "order.pdf", Signed(basis), "application/pdf")))
        {
            await ExpectTooComplexAsync(response);
        }

        // The server is alive and the document still waits for the signature.
        var details = await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}");
        Assert.Empty(details.Signatures);
        Assert.NotEqual(DocumentStatus.Signed, details.Status);
    }

    /// <summary>
    /// Checks the refusal of a PDF too complex to read: 400 <c>signature_unreadable</c> naming the PDF (not the
    /// signature value, which the server never reached).
    /// </summary>
    /// <param name="response">The response.</param>
    /// <returns>A task.</returns>
    private static async Task ExpectTooComplexAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal("signature_unreadable", problem.RootElement.GetProperty("code").GetString());
        Assert.Contains("PDF", problem.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A PDF whose page tree holds an entry nested <see cref="Levels"/> arrays deep, with a valid cross-reference.
    /// </summary>
    /// <returns>The file as text and the offset of its cross-reference.</returns>
    private static (string Text, int Xref) Deep()
    {
        var text = new StringBuilder("%PDF-1.7\n");
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 /X " + new string('[', Levels) + new string(']', Levels) + " >>",
        ];
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(text.Length);
            text.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }

        var xref = text.Length;
        text.Append("xref\n0 3\n0000000000 65535 f \n");
        foreach (var offset in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 3 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return (text.ToString(), xref);
    }

    /// <summary>
    /// Appends a signature to a PDF: an incremental update with a signature dictionary whose byte range covers
    /// everything but its contents (which hold no real signature: the server refuses the PDF before reading it).
    /// </summary>
    /// <param name="basis">The PDF and the offset of its cross-reference.</param>
    /// <returns>The signed PDF.</returns>
    private static byte[] Signed((string Text, int Xref) basis)
    {
        const string Placeholder = "/ByteRange [0 0000000000 0000000000 0000000000]";
        var text = new StringBuilder(basis.Text);
        var signature = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {Placeholder} /Contents <{new string('0', 64)}> >>\nendobj\n");
        var xref = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"xref\n3 1\n{signature:D10} 00000 n \ntrailer\n<< /Size 4 /Prev {basis.Xref} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        var pdf = text.ToString();
        var first = pdf.IndexOf('<', pdf.IndexOf("/Contents", signature, StringComparison.Ordinal));
        var second = pdf.IndexOf('>', first) + 1;
        var range = string.Create(CultureInfo.InvariantCulture, $"/ByteRange [0 {first:D10} {second:D10} {pdf.Length - second:D10}]");
        return Encoding.Latin1.GetBytes(pdf.Replace(Placeholder, range, StringComparison.Ordinal));
    }
}
