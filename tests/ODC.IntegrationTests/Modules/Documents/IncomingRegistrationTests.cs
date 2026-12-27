using System.Net;
using System.Text.Json;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Registration.Queries.GetIncomingOptions;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The registration of an incoming document over HTTP, as the page sends it: a form binds no list for tags or own fields
/// the registrar left out, which a call of the handler never shows.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class IncomingRegistrationTests(OdcApplication app)
{
    /// <summary>
    /// The address of the incoming documents.
    /// </summary>
    private const string Address = "/api/v1/incoming-documents";

    [Fact]
    public async Task An_incoming_document_is_registered_without_tags_or_own_fields()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var options = await director.GetAsync<IncomingOptionsDto>($"{Address}/options");
        var unit = options.Units[0].Id;
        var journal = options.Journals.First(j => j.UnitIds.Count == 0 || j.UnitIds.Contains(unit)).Id;
        (string Name, string Value)[] fields =
        [
            ("Title", $"Лист {Guid.NewGuid():N}"),
            ("TypeId", BuiltInDocumentTypes.Memo.ToString()),
            ("OrganizationUnitId", unit.ToString()),
            ("JournalId", journal.ToString()),
            ("CorrespondentName", "Міська рада"),
        ];

        using var answer = await director.SendFormAsync(HttpMethod.Post, Address, fields, UploadedFile.Text("file", "letter.txt", "Шановні колеги!"));

        await ApiClient.ExpectAsync(answer, HttpStatusCode.Created);
        using var created = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = created.RootElement.GetProperty("id").GetGuid();
        using var registration = await director.GetAsync($"/api/v1/documents/{id}/registration");
        Assert.Equal(HttpStatusCode.OK, registration.StatusCode);
    }

    [Fact]
    public async Task A_received_file_is_read_before_it_is_registered()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);

        using var answer = await director.SendFormAsync(HttpMethod.Post, $"{Address}/readings", [("recognize", "false")], UploadedFile.Text("file", "letter.txt", "Лист № 5/1 від 01.02.2026"));

        await ApiClient.ExpectAsync(answer, HttpStatusCode.OK);
        using var read = JsonDocument.Parse(await answer.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("Read", read.RootElement.GetProperty("state").GetString());
        Assert.Contains(read.RootElement.GetProperty("values").EnumerateArray(), static v => v.GetProperty("field").GetString() == "Number" && v.GetProperty("value").GetString() == "5/1");
    }
}
