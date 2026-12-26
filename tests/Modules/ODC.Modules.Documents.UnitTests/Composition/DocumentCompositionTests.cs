using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Composition.Commands.ComposeDocument;
using ODC.Modules.Documents.Composition.Services;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;
using ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Composition;

/// <summary>
/// The file the cabinet makes of a template or of a text written in it: who makes it, when it is made again, and that a
/// document whose file is behind is never sent.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentCompositionTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// A text written in the cabinet.
    /// </summary>
    private static readonly DocumentSource Text = new(null, "<p>Надати <strong>відпустку</strong>.</p>");

    [Fact]
    public async Task A_template_is_filled_in_as_a_Word_file_while_there_is_no_converter()
    {
        var id = await FromTemplateAsync("{{title}} № {{number}} від {{date}}: {{author_name}}, {{signer1_name}}{{signer2_name}}");

        var file = (await ComposeAsync(id)).Ok();

        Assert.False(file.IsPdf);
        Assert.EndsWith(".docx", file.FileName, StringComparison.Ordinal);
        var document = await FindAsync(id);
        Assert.False(document.AwaitsFile);
        Assert.Equal(
            $"Наказ про відпустки № {document.RegistrationNumber} від 21.10.2026: {World.AuthorA.FullName}, {World.SignerA.FullName}",
            DocxFixture.TextOf(World.Files.Stored[document.File.StorageKey]));
        Assert.Contains(AuditActions.DocumentComposed, World.Audit.Actions());
    }

    [Fact]
    public async Task With_a_converter_the_file_is_its_PDF()
    {
        World.Converter.Answer = "%PDF-1.7 converted"u8.ToArray();
        var id = await FromTemplateAsync("{{title}}");

        Assert.True((await ComposeAsync(id)).Ok().IsPdf);

        Assert.Equal("Наказ про відпустки", DocxFixture.TextOf(Assert.Single(World.Converter.Given)));
        Assert.Equal("%PDF-1.7 converted"u8.ToArray(), World.Files.Stored[(await FindAsync(id)).File.StorageKey]);
    }

    [Fact]
    public async Task A_failed_conversion_leaves_the_document_awaiting_its_file()
    {
        World.Converter.Answer = new Error(LibreOfficeConverter.FailedCode, "failed", ErrorType.Unavailable);
        var id = await FromTemplateAsync("{{title}}");
        var before = World.Files.Stored.Count;

        Assert.Equal(LibreOfficeConverter.FailedCode, (await ComposeAsync(id)).Error?.Code);

        Assert.True((await FindAsync(id)).AwaitsFile);
        Assert.Equal(before, World.Files.Stored.Count);
        Assert.DoesNotContain(AuditActions.DocumentComposed, World.Audit.Actions());
    }

    [Fact]
    public async Task The_same_text_keeps_its_file_and_another_one_replaces_it()
    {
        var id = await FromAsync(Text);
        var first = (await ComposeAsync(id)).Ok();
        Assert.True(first.IsPdf);
        var key = (await FindAsync(id)).File.StorageKey;

        Assert.True((await SaveAsync(id, null)).IsSuccess);
        Assert.True((await FindAsync(id)).AwaitsFile);
        Assert.Equal(first.Sha256, (await ComposeAsync(id)).Ok().Sha256);
        Assert.Equal(key, (await FindAsync(id)).File.StorageKey);

        Assert.True((await SaveAsync(id, new DocumentSource(null, "<p>Інший текст</p>"))).IsSuccess);
        Assert.NotEqual(first.Sha256, (await ComposeAsync(id)).Ok().Sha256);
        Assert.Contains(key, World.Files.Deleted);
    }

    [Fact]
    public async Task A_document_whose_file_is_behind_is_never_sent()
    {
        var author = Member(World.AuthorA);
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create([World.SignerA], submit: true) with { File = null, Source = Text })).Failure());

        var id = await FromAsync(Text);
        Assert.False((await SaveAsync(id, null, submit: true)).IsSuccess);
        Assert.Equal(DocumentStatus.Draft, (await FindAsync(id)).Status);
    }

    [Fact]
    public async Task The_text_is_kept_only_as_the_schema_of_a_document_allows()
    {
        var id = await FromAsync(new DocumentSource(null, "<p onclick=\"a()\">Текст<img src=\"https://example.com/a.png\"></p><script>a()</script>"));

        Assert.Equal("<p>Текст</p>", (await FindAsync(id)).BodyHtml);
    }

    [Fact]
    public async Task An_uploaded_file_ends_the_text()
    {
        var id = await FromAsync(Text);

        Assert.True((await SaveAsync(id, null, file: Upload("own.pdf"))).IsSuccess);

        var document = await FindAsync(id);
        Assert.Equal((null, false, "own.pdf"), (document.BodyHtml, document.AwaitsFile, document.File.FileName));
        Assert.Equal(ErrorType.Validation, (await ComposeAsync(id)).Failure());
    }

    [Fact]
    public async Task A_document_is_made_of_one_thing()
    {
        var author = Member(World.AuthorA);

        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create([World.SignerA]) with { File = null })).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create([World.SignerA]) with { Source = Text })).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create([World.SignerA]) with { File = null, Source = new DocumentSource(null, "<p> </p>") })).Failure());
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(Create([World.SignerA]) with { File = null, Source = new DocumentSource(Guid.CreateVersion7(), null) })).Failure());
    }

    [Fact]
    public async Task A_template_of_another_type_or_an_inactive_one_is_refused()
    {
        var template = await AddTemplateAsync("{{title}}");
        var author = Member(World.AuthorA);
        var wanted = Create([World.SignerA]) with { File = null, Source = new DocumentSource(template, null) };
        Assert.Equal(ErrorType.Validation, (await author.SendAsync(wanted with { DocumentTypeId = BuiltInDocumentTypes.Memo })).Failure());

        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateDocumentTemplateCommand(template, "Шаблон", false, null))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(wanted)).Failure());
    }

    [Fact]
    public async Task Nobody_but_the_author_makes_the_file()
    {
        var id = await FromAsync(Text);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new ComposeDocumentCommand(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.ReaderA).SendAsync(new ComposeDocumentCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await ComposeAsync(Guid.CreateVersion7())).Failure());
    }

    [Fact]
    public async Task A_card_that_showed_the_former_file_does_not_send_the_new_one()
    {
        var id = await FromAsync(Text);
        var shown = await SendingAsync(id);
        (await ComposeAsync(id)).Ok();
        Assert.Equal("concurrency", (await Member(World.AuthorA).SendAsync(shown)).Error?.Code);

        // The same content keeps the file, so nothing is new to its author.
        shown = await SendingAsync(id);
        (await ComposeAsync(id)).Ok();
        Assert.True((await Member(World.AuthorA).SendAsync(shown)).IsSuccess);
    }

    [Fact]
    public async Task A_sent_document_is_frozen()
    {
        var id = await FromAsync(Text);
        (await ComposeAsync(id)).Ok();
        Assert.True((await Member(World.AuthorA).SendAsync(await SendingAsync(id))).IsSuccess);

        Assert.False((await ComposeAsync(id)).IsSuccess);
        Assert.Equal(DocumentStatus.InSigning, (await FindAsync(id)).Status);
    }

    /// <summary>
    /// Makes the file of a document as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The result.</returns>
    private Task<Result<DocumentFileInfoDto>> ComposeAsync(Guid id) => Member(World.AuthorA).SendAsync(new ComposeDocumentCommand(id));

    /// <summary>
    /// Registers a draft made of a template or a text.
    /// </summary>
    /// <param name="source">What it is made of.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> FromAsync(DocumentSource source)
        => (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { File = null, Source = source })).Ok();

    /// <summary>
    /// Adds a template of the orders.
    /// </summary>
    /// <param name="text">Its text.</param>
    /// <returns>The template.</returns>
    private async Task<Guid> AddTemplateAsync(string text)
    {
        var content = DocxFixture.Build(DocxFixture.Paragraph(text));
        var upload = new FileUpload(new MemoryStream(content), "template.docx", "application/octet-stream", content.Length);
        return (await Member(World.RegistrarA).SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", upload))).Ok();
    }

    /// <summary>
    /// Registers a draft made of a new template.
    /// </summary>
    /// <param name="text">The text of the template.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> FromTemplateAsync(string text) => await FromAsync(new DocumentSource(await AddTemplateAsync(text), null));

    /// <summary>
    /// Saves a draft again as its author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="source">What it is made of now, or null for the same.</param>
    /// <param name="submit">Whether to send it.</param>
    /// <param name="file">A new file.</param>
    /// <returns>The result.</returns>
    private async Task<Result> SaveAsync(Guid id, DocumentSource? source, bool submit = false, FileUpload? file = null)
        => await Member(World.AuthorA).SendAsync(new UpdateDocumentCommand(
            id, await RevisionAsync(id), "Наказ про відпустки", "Опис", BuiltInDocumentTypes.Order, World.World.AHr.Id, RouteOf.Sequence(World.SignerA.Id), Cades, submit, file, Source: source));

    /// <summary>
    /// Reads a document as the database holds it.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The document as it is stored.</returns>
    private Task<Document> FindAsync(Guid id) => World.Db.Set<Document>().AsNoTracking().SingleAsync(d => d.Id == id, Token);
}
