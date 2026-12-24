using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// A hostile PDF sent to the server (review R3-T02): 300 000 nested arrays overflowed the stack of the recursive reader
/// and killed the whole process. Through both ways a PDF signature reaches the server — the signing tool's files and a
/// document's signature — it is now refused with 400 <c>signature_unreadable</c>, and the server goes on answering.
/// So is a signed version of a few kilobytes whose compressed cross-reference streams name millions of entries (review
/// R3-Q01: each section held its entries until all were merged, gigabytes for one check), and so is one whose objects
/// are written inside one another's strings (review R3-V01: a hundred nested pages sharing one content of a few
/// megabytes made the check build every page whole, more than a gigabyte for an 8 MB file), and so is a stream whose
/// <c>/Length</c> names itself (review R3-W01: a PDF of a few hundred bytes ended the process).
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
        await ConfirmAsync(engineer, "Коваленко", "Марія Андріївна", "3000055555");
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
    public async Task Cross_reference_streams_of_millions_of_entries_are_refused_within_little_memory()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        await ConfirmAsync(engineer, "Коваленко", "Марія Андріївна", "3000055555");

        // Twelve sections of 350 000 entries each: none passes a limit alone and the file names fewer numbers than it
        // may (they list the same ones), but together they pass the 4 million entries a check reads (review R7-V05: the
        // limit holds for the whole check, never one section at a time).
        var basis = XrefStreams(Deep(levels: 1), sections: 12, rows: 350_000);
        var before = GC.GetTotalAllocatedBytes(precise: true);

        using (var response = await SendToolAsync(engineer, basis, Signed(basis)))
        {
            await ExpectTooComplexAsync(response);
        }

        // The whole process (the host and the test together) allocated far less than the 2.4 GB the check took before.
        Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, 400L * 1024 * 1024);
        using var list = await engineer.GetAsync("/api/v1/signing/files");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);

        // The control: two such sections are read whole, and the check goes on to the signature value itself, which
        // holds no signature (refused as unreadable, but not for the PDF).
        var two = XrefStreams(Deep(levels: 1), sections: 2, rows: 350_000);
        using (var response = await SendToolAsync(engineer, two, Signed(two)))
        {
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
            using var problem = JsonDocument.Parse(body);
            Assert.Equal("signature_unreadable", problem.RootElement.GetProperty("code").GetString());
            Assert.DoesNotContain("PDF", problem.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Objects_written_inside_one_another_are_refused_within_little_memory()
    {
        // The number is confirmed first (review R7-W03): without it the signing tool refuses before the PDF is read, and
        // the answer would say nothing about the reader.
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        await ConfirmAsync(engineer, "Коваленко", "Марія Андріївна", "3000055555");
        var basis = Overlapping(pages: 100, content: 4 * 1024 * 1024);
        var signed = Signed(basis, redefined: (4, "[1 2 3 4]"));
        var before = GC.GetTotalAllocatedBytes(precise: true);

        using (var response = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/signing/files",
            [("Format", nameof(SignatureFormat.PAdES)), ("Packaging", nameof(SignaturePackaging.Enveloped)), ("Level", "B-B")],
            new UploadedFile("signature", "order.pdf", signed, "application/pdf"),
            new UploadedFile("files", "order.pdf", Encoding.Latin1.GetBytes(basis.Text), "application/pdf")))
        {
            await ExpectTooComplexAsync(response);
        }

        // The whole process allocated far less than the hundred copies of the content the check built before.
        Assert.InRange(GC.GetTotalAllocatedBytes(precise: true) - before, 0, 300L * 1024 * 1024);
        using var list = await engineer.GetAsync("/api/v1/signing/files");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    public async Task A_stream_whose_length_names_itself_is_refused_and_the_server_keeps_running()
    {
        // The reviewer's file (review R3-W01): resolving the length of 5 0 obj << /Length 5 0 R >> read the stream again
        // until the stack overflowed and the process ended for every organization. The signature's update defines the
        // stream again, so the check reads it.
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        await ConfirmAsync(engineer, "Коваленко", "Марія Андріївна", "3000055555");
        var basis = SelfLength();

        using (var response = await SendToolAsync(engineer, basis, Signed(basis, redefined: (5, "[1 2 3 4]"))))
        {
            await ExpectTooComplexAsync(response);
        }

        using var list = await engineer.GetAsync("/api/v1/signing/files");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
    }

    [Fact]
    public async Task A_deeply_nested_pdf_signed_as_a_document_is_refused_and_the_server_keeps_running()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        await ConfirmAsync(director, "Шевченко", "Олександр Іванович", "1234567899");
        var basis = Deep();
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];
        Guid id;
        using (var created = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [
                ("Title", "Наказ у PDF"),
                ("TypeId", BuiltInDocumentTypes.Memo.ToString()),
                ("OrganizationUnitId", unit.Id.ToString()),
                ("Stages[0].Participants[0].UserId", director.Context!.User!.Id.ToString()),
                ("Stages[0].Participants[0].Role", nameof(ParticipantRole.Sign)),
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
    /// Sends a PDF signature of a file to the signing tool's copies.
    /// </summary>
    /// <param name="person">The person's client.</param>
    /// <param name="basis">The file signed.</param>
    /// <param name="signed">The signed PDF.</param>
    /// <returns>The response.</returns>
    private static Task<HttpResponseMessage> SendToolAsync(ApiClient person, (string Text, int Xref) basis, byte[] signed)
        => person.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/signing/files",
            [("Format", nameof(SignatureFormat.PAdES)), ("Packaging", nameof(SignaturePackaging.Enveloped)), ("Level", "B-B")],
            new UploadedFile("signature", "order.pdf", signed, "application/pdf"),
            new UploadedFile("files", "order.pdf", Encoding.Latin1.GetBytes(basis.Text), "application/pdf"));

    /// <summary>
    /// Checks the refusal of a PDF too complex or broken to read: 400 <c>signature_unreadable</c> naming the PDF (not
    /// the signature value, which the server never reached).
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
    /// A PDF followed by revisions that are compressed cross-reference streams of one-byte rows (free entries of the
    /// same numbers), a few kilobytes each.
    /// </summary>
    /// <param name="basis">The PDF and the offset of its cross-reference.</param>
    /// <param name="sections">How many streams.</param>
    /// <param name="rows">How many entries each lists.</param>
    /// <returns>The file as text and the offset of its newest cross-reference.</returns>
    private static (string Text, int Xref) XrefStreams((string Text, int Xref) basis, int sections, int rows)
    {
        byte[] data;
        using (var buffer = new MemoryStream())
        {
            using (var zlib = new ZLibStream(buffer, CompressionLevel.Optimal, leaveOpen: true))
            {
                zlib.Write(new byte[rows]);
            }

            data = buffer.ToArray();
        }

        var text = new StringBuilder(basis.Text);
        var previous = basis.Xref;
        for (var i = 0; i < sections; i++)
        {
            var at = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{10 + i} 0 obj\n<< /Type /XRef /W [1 0 0] /Index [100 {rows}] /Size {100 + rows} /Prev {previous} /Root 1 0 R /Filter /FlateDecode /Length {data.Length} >> stream\n")
                .Append(Encoding.Latin1.GetString(data))
                .Append(CultureInfo.InvariantCulture, $"\nendstream\nendobj\nstartxref\n{at}\n%%EOF\n");
            previous = at;
        }

        return (text.ToString(), previous);
    }

    /// <summary>
    /// A PDF whose page tree holds an entry nested <paramref name="levels"/> arrays deep, with a valid cross-reference.
    /// </summary>
    /// <param name="levels">How deep the arrays nest.</param>
    /// <returns>The file as text and the offset of its cross-reference.</returns>
    private static (string Text, int Xref) Deep(int levels = Levels)
    {
        var text = new StringBuilder("%PDF-1.7\n");
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [] /Count 0 /X " + new string('[', levels) + new string(']', levels) + " >>",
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
    /// A PDF of one page (object 10) whose content stream 5 takes its <c>/Length</c> from itself (review R3-W01).
    /// </summary>
    /// <returns>The file as text and the offset of its cross-reference.</returns>
    private static (string Text, int Xref) SelfLength()
    {
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new SortedDictionary<int, int>();
        (int Number, string Body)[] objects =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, "<< /Type /Pages /Kids [10 0 R] /Count 1 >>"),
            (5, "<< /Length 5 0 R >> stream\nBT /F1 12 Tf (Pay 100) Tj ET\nendstream"),
            (10, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Contents 5 0 R >>"),
        ];
        foreach (var (number, body) in objects)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var xref = text.Length;
        text.Append("xref\n0 1\n0000000000 65535 f \n");
        foreach (var (number, offset) in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size 11 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return (text.ToString(), xref);
    }

    /// <summary>
    /// A PDF whose page tree holds <paramref name="pages"/> pages (objects 10 on) and an array (object 4); each page is
    /// written inside the literal string of the one before and the last one holds <paramref name="content"/> bytes, so
    /// the string of every page holds all that follows it. The cross-reference lists each page where it begins.
    /// </summary>
    /// <param name="pages">How many pages.</param>
    /// <param name="content">How many bytes the last page's string holds.</param>
    /// <returns>The file as text and the offset of its cross-reference.</returns>
    private static (string Text, int Xref) Overlapping(int pages, int content)
    {
        var kids = string.Join(' ', Enumerable.Range(10, pages).Select(static n => string.Create(CultureInfo.InvariantCulture, $"{n} 0 R")));
        var text = new StringBuilder("%PDF-1.7\n");
        var offsets = new SortedDictionary<int, int>();
        (int Number, string Body)[] objects =
        [
            (1, "<< /Type /Catalog /Pages 2 0 R >>"),
            (2, string.Create(CultureInfo.InvariantCulture, $"<< /Type /Pages /Kids [{kids}] /Count {pages} >>")),
            (4, "[1 2 3]"),
        ];
        foreach (var (number, body) in objects)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        for (var number = 10; number < 10 + pages; number++)
        {
            offsets[number] = text.Length;
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /X (");
        }

        text.Append('x', content);
        for (var number = 10; number < 10 + pages; number++)
        {
            text.Append(") >>\nendobj\n");
        }

        var xref = text.Length;
        text.Append("xref\n0 1\n0000000000 65535 f \n");
        foreach (var (number, offset) in offsets)
        {
            text.Append(CultureInfo.InvariantCulture, $"{number} 1\n{offset:D10} 00000 n \n");
        }

        text.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {10 + pages} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return (text.ToString(), xref);
    }

    /// <summary>
    /// Appends a signature to a PDF: an incremental update with a signature dictionary whose byte range covers
    /// everything but its contents (which hold no real signature: the server refuses the PDF before reading it). Its
    /// <c>/Size</c> keeps the signed version's and covers the update's numbers (review R3-X04).
    /// </summary>
    /// <param name="basis">The PDF and the offset of its cross-reference.</param>
    /// <param name="redefined">An object the update defines again, if any.</param>
    /// <returns>The signed PDF.</returns>
    private static byte[] Signed((string Text, int Xref) basis, (int Number, string Body)? redefined = null)
    {
        const string Placeholder = "/ByteRange [0 0000000000 0000000000 0000000000]";
        var text = new StringBuilder(basis.Text);
        var entries = new StringBuilder();
        if (redefined is var (number, body))
        {
            entries.Append(CultureInfo.InvariantCulture, $"{number} 1\n{text.Length:D10} 00000 n \n");
            text.Append(CultureInfo.InvariantCulture, $"{number} 0 obj\n{body}\nendobj\n");
        }

        var signature = text.Length;
        text.Append(CultureInfo.InvariantCulture, $"3 0 obj\n<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /ETSI.CAdES.detached {Placeholder} /Contents <{new string('0', 64)}> >>\nendobj\n");
        var xref = text.Length;
        var sizeAt = basis.Text.IndexOf("/Size ", basis.Xref, StringComparison.Ordinal) + "/Size ".Length;
        var digits = basis.Text.AsSpan(sizeAt);
        var size = Math.Max(int.Parse(digits[..digits.IndexOfAnyExceptInRange('0', '9')], CultureInfo.InvariantCulture), Math.Max(3, redefined?.Number ?? 0) + 1);
        text.Append(CultureInfo.InvariantCulture, $"xref\n3 1\n{signature:D10} 00000 n \n{entries}trailer\n<< /Size {size} /Prev {basis.Xref} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");

        var pdf = text.ToString();
        var first = pdf.IndexOf('<', pdf.IndexOf("/Contents", signature, StringComparison.Ordinal));
        var second = pdf.IndexOf('>', first) + 1;
        var range = string.Create(CultureInfo.InvariantCulture, $"/ByteRange [0 {first:D10} {second:D10} {pdf.Length - second:D10}]");
        return Encoding.Latin1.GetBytes(pdf.Replace(Placeholder, range, StringComparison.Ordinal));
    }

    /// <summary>
    /// Binds the demo person's taxpayer number to their account (nobody signs before: review R2-V01) with a key of the
    /// test CA, unless an earlier test did.
    /// </summary>
    /// <param name="person">The person's client.</param>
    /// <param name="surname">The surname.</param>
    /// <param name="givenNames">The given names.</param>
    /// <param name="taxNumber">The person's number.</param>
    /// <returns>A task.</returns>
    private async Task ConfirmAsync(ApiClient person, string surname, string givenNames, string taxNumber)
    {
        var now = app.Clock.GetUtcNow();
        using var key = app.Authority.Issue(TestAuthority.Person(surname, givenNames, taxNumber), now.AddDays(-1), now.AddYears(1));
        await TaxNumbers.ConfirmAsync(person, key, now);
    }
}
