using System.Net;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Dtos;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// A document whose text was written in the cabinet, through the API: the form without a file, the PDF the server makes and
/// the sending that waits for it.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class ComposedDocumentTests(OdcApplication app)
{
    [Fact]
    public async Task A_text_written_in_the_cabinet_is_sent_only_as_its_PDF()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        var units = await engineer.GetAsync<List<UnitOptionDto>>("/api/v1/documents/author-units");
        using var saved = await engineer.SendFormAsync(
            HttpMethod.Post,
            "/api/v1/documents",
            [
                ("Title", "Записка про відпустку"),
                ("TypeId", BuiltInDocumentTypes.Memo.ToString()),
                ("OrganizationUnitId", units[0].Id.ToString()),
                ("Stages[0].Participants[0].UserId", director.Context!.User!.Id.ToString()),
                ("Stages[0].Participants[0].Role", nameof(ParticipantRole.Sign)),
                ("BodyHtml", "<p>Прошу надати <strong>відпустку</strong>.</p>"),
                ("Submit", "false"),
            ]);
        var id = (await ApiClient.ReadAsync<CreatedIdDto>(saved)).Id;

        // The sending names the revision the card tells; the file made meanwhile is a newer one.
        var draft = await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}");
        using var early = await engineer.PutAsync($"/api/v1/documents/{id}/status", new DocumentStatusRequestDto(DocumentStatus.InSigning, draft.Revision));
        Assert.Equal(HttpStatusCode.BadRequest, early.StatusCode);

        var file = await engineer.PostAsync<DocumentFileInfoDto>($"/api/v1/documents/{id}/composition", new { });
        Assert.True(file.IsPdf);
        await ApiClient.ExpectAsync(await engineer.PutAsync($"/api/v1/documents/{id}/status", new DocumentStatusRequestDto(DocumentStatus.InSigning)), HttpStatusCode.BadRequest);
        await ApiClient.ExpectAsync(await engineer.PutAsync($"/api/v1/documents/{id}/status", new DocumentStatusRequestDto(DocumentStatus.InSigning, draft.Revision)), HttpStatusCode.Conflict);
        draft = await engineer.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}");
        await ApiClient.ExpectAsync(await engineer.PutAsync($"/api/v1/documents/{id}/status", new DocumentStatusRequestDto(DocumentStatus.InSigning, draft.Revision)), HttpStatusCode.NoContent);

        Assert.Equal(file.Sha256, (await director.GetAsync<DocumentDetailsDto>($"/api/v1/documents/{id}")).File.Sha256);
    }
}
