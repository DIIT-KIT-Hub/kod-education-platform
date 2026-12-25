using System.Net;
using ODC.Modules.Documents.Packs.Commands.InstallDocumentPack;
using ODC.Modules.Documents.Packs.Domain;
using ODC.Modules.Documents.Packs.Queries.GetDocumentPack;
using ODC.Modules.Documents.Packs.Queries.ListDocumentPacks;

namespace ODC.IntegrationTests.Modules.Documents;

/// <summary>
/// The ready-made packs of document types through the API: an installation stays in the database of its organization.
/// </summary>
/// <param name="app">The application.</param>
[Collection(IntegrationCollection.Name)]
public sealed class DocumentPackTests(OdcApplication app)
{
    [Fact]
    public async Task A_pack_installed_in_one_organization_leaves_the_others_as_they_were()
    {
        using var director = await app.Accounts.SignInAsync(Demo.Director);
        using var fund = await app.Accounts.SignInAsync(Demo.FundHead);

        var done = await fund.PostAsync<DocumentPackInstallationDto>("/api/v1/document-packs/education/installation", new InstallDocumentPackRequestDto(["education-syllabus"], false));
        Assert.Single(done.Types);

        Assert.Equal(DocumentPackItemState.Exists, StateOf(await fund.GetAsync<DocumentPackPreviewDto>("/api/v1/document-packs/education")));
        Assert.Equal(DocumentPackItemState.New, StateOf(await director.GetAsync<DocumentPackPreviewDto>("/api/v1/document-packs/education")));
        Assert.NotNull((await fund.GetAsync<List<DocumentPackDto>>("/api/v1/document-packs")).Single(static p => p.Id == "education").Installation);
        Assert.Null((await director.GetAsync<List<DocumentPackDto>>("/api/v1/document-packs")).Single(static p => p.Id == "education").Installation);
    }

    [Fact]
    public async Task An_employee_neither_sees_nor_installs_the_packs()
    {
        using var engineer = await app.Accounts.SignInAsync(Demo.Engineer);

        using var list = await engineer.GetAsync("/api/v1/document-packs");
        using var installation = await engineer.PostAsync("/api/v1/document-packs/hr/installation", new InstallDocumentPackRequestDto(["hr-hire"], false));

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, installation.StatusCode);
    }

    /// <summary>
    /// What installing does with the type the test installs.
    /// </summary>
    /// <param name="preview">The preview.</param>
    /// <returns>The state.</returns>
    private static DocumentPackItemState StateOf(DocumentPackPreviewDto preview) => preview.Types.Single(static t => t.Code == "education-syllabus").State;
}
