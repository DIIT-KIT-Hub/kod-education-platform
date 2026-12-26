using System.Globalization;
using System.Net;
using System.Text;
using ODC.Modules.Documents.Documents.Commands.RejectDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// Documents through the API: registration with a file and a signing route, who sees them, the file, the rejection, and
/// signers from another organization (which the move to a database per organization has to keep working).
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DocumentTests(OdcApplication app)
{
    [Fact]
    public async Task A_submitted_document_waits_for_its_signer_and_stays_hidden_from_another_organization()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var outsider = await app.Accounts.SignInAsync(Demo.FundEmployee);
        const string text = "Наказ про відпустку";

        var id = await DocumentRegistry.SubmitAsync(engineer, "Наказ № 1", text, director.Context!.User!.Id);

        var awaiting = await director.GetAsync<PagedResult<DocumentListItemDto>>("/api/v1/documents?scope=AwaitingMe&pageSize=100");
        var item = Assert.Single(awaiting.Items, d => d.Id == id);
        Assert.Equal(ParticipantRole.Sign, item.AwaitedRole);
        Assert.Equal(DocumentStatus.InSigning, item.Status);

        using var file = await engineer.GetAsync($"/api/v1/documents/{id}/file");
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        Assert.Equal(text, Encoding.UTF8.GetString(await file.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)));

        using var hidden = await outsider.GetAsync($"/api/v1/documents/{id}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        using var hiddenFile = await outsider.GetAsync($"/api/v1/documents/{id}/file");
        Assert.Equal(HttpStatusCode.NotFound, hiddenFile.StatusCode);
        var outsiders = await outsider.GetAsync<PagedResult<DocumentListItemDto>>("/api/v1/documents?pageSize=100");
        Assert.DoesNotContain(outsiders.Items, d => d.Id == id);
    }

    [Fact]
    public async Task A_signer_rejects_a_document_with_a_reason()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var headOfIt = await app.Accounts.SignInAsync(Demo.HeadOfIt);
        var id = await DocumentRegistry.SubmitAsync(engineer, "Службова записка", "Прошу закупити ноутбук", headOfIt.Context!.User!.Id);

        await ApiClient.ExpectAsync(await headOfIt.PostAsync($"/api/v1/documents/{id}/rejections", new RejectionRequestDto("Немає бюджету")), HttpStatusCode.Created);

        var details = await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}");
        Assert.Equal(DocumentStatus.Rejected, details.Status);
        Assert.Contains(details.Stages.SelectMany(static s => s.Participants), static s => s.Comment == "Немає бюджету");
    }

    [Fact]
    public async Task A_signer_from_another_organization_sees_only_the_document_to_sign()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var fundHead = await app.Accounts.SignInAsync(Demo.FundHead);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var id = await DocumentRegistry.SubmitAsync(engineer, "Договір про співпрацю", "Текст договору", fundHead.Context!.User!.Id);
        var unrelated = await DocumentRegistry.SubmitAsync(engineer, "Внутрішній наказ", "Лише для своїх", director.Context!.User!.Id);

        // The document lives in the engineer's organization: the head of the fund signs there as a guest.
        var details = await fundHead.GetAsync<DocumentDetailsDto>($"/o/ORG/api/v1/documents/{id}");
        Assert.True(details.Actions.CanSign);
        using var other = await fundHead.GetAsync($"/o/ORG/api/v1/documents/{unrelated}");
        Assert.Equal(HttpStatusCode.NotFound, other.StatusCode);
    }

    [Fact]
    public async Task A_draft_without_signers_is_saved_from_a_form_that_sends_no_signer_list()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];

        // The client leaves an empty route out of the form, so the server binds no stages at all.
        using var response = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "Чернетка без підписантів"), ("TypeId", BuiltInDocumentTypes.Memo.ToString()), ("OrganizationUnitId", unit.Id.ToString())],
            UploadedFile.Text("file", "draft.txt", "Чернетка"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task A_change_names_the_revision_it_was_made_from_and_an_earlier_one_is_refused()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];
        (string Name, string Value)[] fields = [("TypeId", BuiltInDocumentTypes.Memo.ToString()), ("OrganizationUnitId", unit.Id.ToString())];
        using var created = await engineer.SendFormAsync(HttpMethod.Post, "/api/v1/documents", [("Title", "Чернетка"), .. fields], UploadedFile.Text("file", "draft.txt", "Чернетка"));
        var id = (await ApiClient.ReadAsync<CreatedIdDto>(created)).Id;
        var revision = Assert.NotNull((await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}")).Revision).ToString(CultureInfo.InvariantCulture);

        using var unnamed = await engineer.SendFormAsync(HttpMethod.Put, $"/api/v1/documents/{id}", [("Title", "Без версії"), .. fields]);
        Assert.Equal((HttpStatusCode.BadRequest, "validation"), (unnamed.StatusCode, await ApiClient.ProblemCodeAsync(unnamed)));

        await ApiClient.ExpectAsync(await engineer.SendFormAsync(HttpMethod.Put, $"/api/v1/documents/{id}", [("Revision", revision), ("Title", "Перше вікно"), .. fields]), HttpStatusCode.NoContent);
        using var stale = await engineer.SendFormAsync(HttpMethod.Put, $"/api/v1/documents/{id}", [("Revision", revision), ("Title", "Друге вікно"), .. fields]);

        Assert.Equal((HttpStatusCode.Conflict, "concurrency"), (stale.StatusCode, await ApiClient.ProblemCodeAsync(stale)));
        Assert.Equal("Перше вікно", (await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}")).Title);

        // A picker leaves out the document it was opened from.
        var others = await engineer.GetAsync<PagedResult<DocumentListItemDto>>($"/api/v1/documents?pageSize=100&exclude={id}&exclude={Guid.NewGuid()}");
        Assert.DoesNotContain(others.Items, d => d.Id == id);
    }

    [Fact]
    public async Task A_document_without_a_supported_file_type_is_refused()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];

        using var response = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "Скрипт"), ("TypeId", BuiltInDocumentTypes.Other.ToString()), ("OrganizationUnitId", unit.Id.ToString())],
            new UploadedFile("file", "run.exe", [0x4D, 0x5A], "application/octet-stream"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_file_whose_content_is_not_its_type_is_refused()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        var unit = (await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units"))[0];

        using var response = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [("Title", "Наказ"), ("TypeId", BuiltInDocumentTypes.Order.ToString()), ("OrganizationUnitId", unit.Id.ToString())],
            new UploadedFile("file", "order.pdf", [0x4D, 0x5A, 0x90, 0x00], "application/pdf"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("file_content_mismatch", await ApiClient.ProblemCodeAsync(response));
    }
}
