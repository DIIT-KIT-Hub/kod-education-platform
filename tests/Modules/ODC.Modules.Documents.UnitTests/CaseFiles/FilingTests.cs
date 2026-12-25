using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.CaseFiles.Commands.FileDocument;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;
using ODC.Modules.Documents.CaseFiles.Queries.GetDocumentCaseFile;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// Putting documents into cases: which ones, where, with their annexes, and what keeps them in their place.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class FilingTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Only_a_document_whose_work_is_over_is_filed()
    {
        var caseFile = await OpenCaseAsync();
        var inSigning = await RegisterAsync(submit: true, World.SignerA);
        var refused = await RegisterAsync(submit: true, World.SignerA);
        await RefuseAsync(refused, World.SignerA);

        foreach (var id in new[] { inSigning, refused })
        {
            Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new FileDocumentCommand(id, caseFile))).Failure());
        }

        Assert.Equal(0, (await CaseAsync(caseFile)).DocumentCount);
    }

    [Fact]
    public async Task A_filed_document_is_shown_with_its_case_and_found_by_it()
    {
        var caseFile = await OpenCaseAsync();
        var id = await SignedAsync();
        _ = await SignedAsync();
        await FileAsync(id, caseFile);
        await FileAsync(id, caseFile);

        Assert.Equal(1, (await CaseAsync(caseFile)).DocumentCount);
        var shown = (await Member(World.AuthorA).SendAsync(new GetDocumentCaseFileQuery(id))).Ok();
        Assert.Equal((caseFile, false, false), (shown.CaseFile?.Id, shown.CanFile, shown.CanHold));
        Assert.Equal(id, Assert.Single((await Member(Keeper).SendAsync(new ListDocumentsQuery { CaseFileId = caseFile })).Ok().Items).Id);
    }

    [Fact]
    public async Task A_document_moves_between_open_cases_and_never_out_of_a_closed_one()
    {
        var first = await OpenCaseAsync(Details("01-01"));
        var second = await OpenCaseAsync(Details("01-02"));
        var id = await SignedAsync();
        await FileAsync(id, first);
        await FileAsync(id, second);
        Assert.Equal((0, 1), ((await CaseAsync(first)).DocumentCount, (await CaseAsync(second)).DocumentCount));

        await CloseAsync(second);
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new FileDocumentCommand(id, first))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new FileDocumentCommand(await SignedAsync(), second))).Failure());
    }

    [Fact]
    public async Task A_document_under_a_hold_stays_where_it_is()
    {
        var first = await OpenCaseAsync(Details("01-01"));
        var second = await OpenCaseAsync(Details("01-02"));
        var id = await SignedAsync();
        await FileAsync(id, first);
        Assert.True((await Member(Head).SendAsync(new PlaceDocumentHoldCommand(id, "Судова справа"))).IsSuccess);

        Assert.Equal(LegalHolds.HeldCode, (await Member(Keeper).SendAsync(new FileDocumentCommand(id, second))).Error?.Code);
    }

    [Fact]
    public async Task An_annex_goes_into_the_case_with_its_main_document()
    {
        var caseFile = await OpenCaseAsync();
        var main = await RegisterAsync(submit: false, World.SignerA);
        var annex = (await Member(World.AuthorA).SendAsync(new AddAnnexCommand(main, Upload("annex.pdf", "%PDF-1.4 annex"), "Додаток"))).Ok();
        await CorrectAsync(main, "Наказ із додатком", submit: true, World.SignerA);
        _ = (await SignAsync(World.SignerA, main)).Ok();

        // A package is signed once each of its documents carries the signature.
        _ = (await SignAsync(World.SignerA, annex)).Ok();

        // An annex is filed through its main document, like every action on a package.
        Assert.Equal(ErrorType.Conflict, (await Member(Keeper).SendAsync(new FileDocumentCommand(annex, caseFile))).Failure());
        await FileAsync(main, caseFile);

        Assert.Equal(2, (await CaseAsync(caseFile)).DocumentCount);
        Assert.Equal(2, await Dated.Documents.CountAsync(d => d.CaseFileId == caseFile, Token));
    }

    [Fact]
    public async Task Whoever_keeps_no_cases_files_nothing()
    {
        var caseFile = await OpenCaseAsync();
        var id = await SignedAsync();

        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(new FileDocumentCommand(id, caseFile))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new FileDocumentCommand(id, Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new FileDocumentCommand(Guid.NewGuid(), caseFile))).Failure());
    }
}
