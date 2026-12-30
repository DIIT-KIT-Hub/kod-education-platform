using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.Templates.Commands.CreateDocumentTemplate;
using ODC.Modules.Documents.Templates.Commands.DeleteDocumentTemplate;
using ODC.Modules.Documents.Templates.Commands.UpdateDocumentTemplate;
using ODC.Modules.Documents.Templates.Domain;
using ODC.Modules.Documents.Templates.Queries.DownloadDocumentTemplate;
using ODC.Modules.Documents.Templates.Queries.ListDocumentTemplates;
using ODC.Modules.Documents.Templates.Queries.ListManagedDocumentTemplates;
using ODC.Modules.Documents.Templates.Queries.ListTemplateFields;
using ODC.Modules.Documents.Templates.Services;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Scanning;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Templates;

/// <summary>
/// The templates of the types of documents: who keeps them, what is refused, and which of them authors are offered.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentTemplateTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_template_is_added_replaced_and_deleted_with_its_files_and_every_step_is_audited()
    {
        var id = (await AddAsync("Наказ про відпустку", "{{title}} {{number}}")).Ok();
        var template = Assert.Single(await ManagedAsync());
        Assert.Equal((id, "Наказ про відпустку", true, true), (template.Id, template.Name, template.IsActive, template.CanDelete));
        Assert.Equal(["title", "number"], template.Placeholders);
        Assert.Empty(template.UnknownPlaceholders);
        var first = Assert.Single(World.Files.In(DocumentTemplateService.Category));

        Assert.True((await Keeper().SendAsync(new UpdateDocumentTemplateCommand(id, "Відпустка", true, Docx("{{date}}")))).IsSuccess);
        Assert.Equal(["date"], Assert.Single(await ManagedAsync()).Placeholders);
        Assert.NotEqual(first, Assert.Single(World.Files.In(DocumentTemplateService.Category)));

        Assert.True((await Keeper().SendAsync(new DeleteDocumentTemplateCommand(id))).IsSuccess);
        Assert.Empty(await ManagedAsync());
        Assert.Empty(World.Files.In(DocumentTemplateService.Category));
        Assert.Equal(
            [AuditActions.DocumentTemplateCreated, AuditActions.DocumentTemplateUpdated, AuditActions.DocumentTemplateDeleted],
            World.Audit.Actions().Where(static a => a.StartsWith("documents.template-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Only_the_permission_keeps_the_templates()
    {
        var id = (await AddAsync("Шаблон", "{{title}}")).Ok();
        var author = Member(World.AuthorA);

        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Інший", Docx("текст")))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new UpdateDocumentTemplateCommand(id, "Інший", false, null))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DeleteDocumentTemplateCommand(id))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DownloadDocumentTemplateQuery(id))).Failure());
    }

    [Fact]
    public async Task A_template_that_is_not_there_is_not_found()
    {
        var id = Guid.CreateVersion7();

        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new UpdateDocumentTemplateCommand(id, "Інший", false, null))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new DeleteDocumentTemplateCommand(id))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new DownloadDocumentTemplateQuery(id))).Failure());
        Assert.False((await Keeper().SendAsync(new ListTemplateFieldsQuery(id))).IsSuccess);
    }

    [Fact]
    public async Task Authors_are_offered_only_active_templates_whose_fields_are_known()
    {
        var good = (await AddAsync("Готовий", "{{title}}")).Ok();
        var idle = (await AddAsync("Неактивний", "{{title}}")).Ok();
        (await AddAsync("З помилкою", "{{sum}}")).Ok();
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTemplateCommand(idle, "Неактивний", false, null))).IsSuccess);

        Assert.Equal(["sum"], (await ManagedAsync()).Single(static t => t.Name == "З помилкою").UnknownPlaceholders);
        Assert.Equal([good], (await Member(World.AuthorA).SendAsync(new ListDocumentTemplatesQuery(BuiltInDocumentTypes.Order))).Select(static t => t.Id));
        Assert.Empty(await Member(World.AuthorA).SendAsync(new ListDocumentTemplatesQuery(BuiltInDocumentTypes.Memo)));
    }

    [Fact]
    public async Task Without_a_type_authors_are_offered_the_templates_of_every_active_type()
    {
        var invoice = (await Keeper().SendAsync(new CreateDocumentTypeCommand("invoice", "Рахунок", Settings(5)))).Ok();
        var retired = (await Keeper().SendAsync(new CreateDocumentTypeCommand("retired", "Довіреність", Settings(1)))).Ok();
        var memo = (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Memo, "Записка", Docx("{{title}}")))).Ok();
        var second = (await AddAsync("Про відпустку", "{{title}}")).Ok();
        var first = (await AddAsync("Про відрядження", "{{title}}")).Ok();
        var bill = (await Keeper().SendAsync(new CreateDocumentTemplateCommand(invoice, "Рахунок на оплату", Docx("{{title}}")))).Ok();
        var old = (await Keeper().SendAsync(new CreateDocumentTemplateCommand(retired, "Довіреність на майно", Docx("{{title}}")))).Ok();
        (await AddAsync("З помилкою", "{{sum}}")).Ok();
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(retired, "Довіреність", Settings(1) with { IsActive = false }))).IsSuccess);

        var offered = await Member(World.AuthorA).SendAsync(new ListDocumentTemplatesQuery(null));

        // By the order of the types (the invoices stand before the orders, those before the memos), then by name.
        Assert.Equal([bill, second, first, memo], offered.Select(static t => t.Id));
        Assert.Equal(["Рахунок", "Наказ", "Наказ", "Службова записка"], offered.Select(static t => t.TypeName));

        // A document that has a retired type may still be made anew from its templates.
        Assert.Equal([old], (await Member(World.AuthorA).SendAsync(new ListDocumentTemplatesQuery(retired))).Select(static t => t.Id));
    }

    [Fact]
    public async Task A_template_tells_what_its_file_holds_and_who_fills_it_in()
    {
        DocumentFieldDefinition[] fields =
        [
            new("days", "Кількість днів", DocumentFieldKind.Number, true, null, []),
            new("unit", "Структурний підрозділ", DocumentFieldKind.Text, false, null, []),
            new("reason", "Підстава", DocumentFieldKind.Text, false, null, []),
        ];
        var type = (await Keeper().SendAsync(new CreateDocumentTypeCommand("leave", "Відпустка", Settings(5) with { Fields = fields }))).Ok();
        (await Keeper().SendAsync(new CreateDocumentTemplateCommand(type, "Наказ про відпустку", Docx("{{number}} {{title}} {{unit}} {{days}} {{number}}")))).Ok();

        var template = Assert.Single(await Member(World.AuthorA).SendAsync(new ListDocumentTemplatesQuery(null)));

        // The own field "unit" wins over the unit of the document; "reason", which the file does not hold, is left out.
        Assert.Equal(
            [("number", TemplateFieldSource.Automatic), ("title", TemplateFieldSource.Title), ("unit", TemplateFieldSource.TypeField), ("days", TemplateFieldSource.TypeField)],
            template.Fields.Select(static f => (f.Key, f.Source)));
        Assert.Equal(["Реєстраційний номер", "Назва документа", "Структурний підрозділ", "Кількість днів"], template.Fields.Select(static f => f.Label));
    }

    [Fact]
    public async Task A_name_is_taken_whatever_its_case()
    {
        (await AddAsync("Шаблон", "{{title}}")).Ok();

        Assert.Equal(DocumentTemplateService.TakenErrorCode, (await AddAsync("ШАБЛОН", "{{title}}")).Error?.Code);
        Assert.Single(World.Files.In(DocumentTemplateService.Category));
    }

    [Fact]
    public async Task A_type_has_a_limited_number_of_templates()
    {
        for (var i = 0; i < DocumentTemplate.MaxPerType; i++)
        {
            (await AddAsync($"Шаблон {i}", "текст")).Ok();
        }

        Assert.Equal("document_template_limit", (await AddAsync("Зайвий", "текст")).Error?.Code);
    }

    [Fact]
    public async Task A_file_that_is_no_template_leaves_nothing()
    {
        var renamed = new FileUpload(new MemoryStream("%PDF-1.4"u8.ToArray()), "a.docx", "application/octet-stream", 8);
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", renamed))).Failure());
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", Upload()))).Failure());
        var large = Docx("текст") with { Length = DocumentTemplateService.MaxFileSize + 1 };
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", large))).Failure());

        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.Set<StorageReservation>().AnyAsync(Token));
    }

    [Fact]
    public async Task A_template_whose_text_declares_a_document_type_is_refused_like_any_unreadable_file()
    {
        // The package opens (its content types and relations are plain); the text is read only when its fields are looked
        // for, and a DTD with an entity of a file of the server is what the reader refuses there.
        const string Text = "<?xml version=\"1.0\"?><!DOCTYPE w [<!ENTITY x SYSTEM \"file:///etc/passwd\">]>"
            + "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:body><w:p><w:r><w:t>&x;</w:t></w:r></w:p></w:body></w:document>";
        var content = DocxFixture.Zip(
            ("[Content_Types].xml", Encoding.UTF8.GetBytes("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/></Types>")),
            ("_rels/.rels", Encoding.UTF8.GetBytes("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"/>")),
            (DocxFixture.Main, Encoding.UTF8.GetBytes(Text)));
        var upload = new FileUpload(new MemoryStream(content), "template.docx", "application/octet-stream", content.Length);

        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", upload))).Failure());

        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.Set<DocumentTemplate>().AnyAsync(Token));
        Assert.False(await World.Db.Set<StorageReservation>().AnyAsync(Token));
    }

    [Fact]
    public async Task A_template_with_malware_is_refused_and_leaves_nothing()
    {
        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Infected("Eicar-Signature");

        Assert.Equal(UploadScan.InfectedCode, (await AddAsync("Шаблон", "текст")).Error?.Code);

        Assert.Empty(World.Files.Stored);
        Assert.False(await World.Db.Set<DocumentTemplate>().AnyAsync(Token));
    }

    [Fact]
    public async Task A_file_is_scanned_before_anything_unpacks_it()
    {
        var id = (await AddAsync("Готовий", "{{title}}")).Ok();
        var kept = Assert.Single(World.Files.In(DocumentTemplateService.Category));

        // An archive by its first bytes only: whatever opens it refuses it for its own reason.
        var unread = (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", Broken()))).Error;
        Assert.Equal(ErrorType.Validation, unread?.Type);
        Assert.NotEqual(UploadScan.InfectedCode, unread?.Code);

        World.Scanner.IsConfigured = true;
        World.Scanner.Answer = ScanResult.Infected("Eicar-Signature");
        Assert.Equal(UploadScan.InfectedCode, (await Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, "Шаблон", Broken()))).Error?.Code);
        Assert.Equal(UploadScan.InfectedCode, (await Keeper().SendAsync(new UpdateDocumentTemplateCommand(id, "Готовий", true, Broken()))).Error?.Code);

        Assert.Equal(kept, Assert.Single(World.Files.In(DocumentTemplateService.Category)));
        Assert.False(await World.Db.Set<StorageReservation>().AnyAsync(Token));
    }

    [Fact]
    public async Task A_template_documents_were_made_from_is_kept()
    {
        var id = (await AddAsync("Шаблон", "{{title}}")).Ok();
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { File = null, Source = new DocumentSource(id, null) })).Ok();

        Assert.Equal(DocumentTemplateService.InUseErrorCode, (await Keeper().SendAsync(new DeleteDocumentTemplateCommand(id))).Error?.Code);
        Assert.False(Assert.Single(await ManagedAsync()).CanDelete);
    }

    [Fact]
    public async Task A_type_with_templates_is_not_deleted()
    {
        var type = (await Keeper().SendAsync(new CreateDocumentTypeCommand("invoice", "Рахунок", new DocumentTypeSettings(null, 200, true, null, false, null, [])))).Ok();
        var template = (await Keeper().SendAsync(new CreateDocumentTemplateCommand(type, "Шаблон", Docx("{{title}}")))).Ok();

        Assert.False((await Keeper().SendAsync(new DeleteDocumentTypeCommand(type))).IsSuccess);
        Assert.True((await Keeper().SendAsync(new DeleteDocumentTemplateCommand(template))).IsSuccess);
        Assert.True((await Keeper().SendAsync(new DeleteDocumentTypeCommand(type))).IsSuccess);
    }

    [Fact]
    public async Task Templates_added_at_the_same_moment_never_pass_the_limit_of_a_type_together()
    {
        for (var i = 1; i < DocumentTemplate.MaxPerType; i++)
        {
            (await AddAsync($"Шаблон {i}", "{{title}}")).Ok();
        }

        var results = await SendAtOnceAsync(World.RegistrarA, static i => new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, $"Новий шаблон {i}", Docx("{{title}}")));

        AssertOneFits(results, "document_template_limit");
        Assert.Equal(DocumentTemplate.MaxPerType, await World.Db.Set<DocumentTemplate>().CountAsync(Token));

        // The files of the refused ones are gone.
        Assert.Equal(DocumentTemplate.MaxPerType, World.Files.In(DocumentTemplateService.Category).Count);
    }

    /// <summary>
    /// The upload of a template.
    /// </summary>
    /// <param name="text">The text of its only paragraph.</param>
    /// <returns>The upload.</returns>
    private static FileUpload Docx(string text)
    {
        var content = DocxFixture.Build(DocxFixture.Paragraph(text));
        return new FileUpload(new MemoryStream(content), "template.docx", "application/octet-stream", content.Length);
    }

    /// <summary>
    /// The upload of a file that begins like a .docx and is none.
    /// </summary>
    /// <returns>The upload.</returns>
    private static FileUpload Broken()
    {
        byte[] content = [0x50, 0x4B, 0x03, 0x04, .. "not an archive at all"u8];
        return new FileUpload(new MemoryStream(content), "template.docx", "application/octet-stream", content.Length);
    }

    /// <summary>
    /// The settings of an active type without fields.
    /// </summary>
    /// <param name="sortOrder">The place in lists.</param>
    /// <returns>The settings.</returns>
    private static DocumentTypeSettings Settings(int sortOrder) => new(null, sortOrder, true, null, false, null, []);

    /// <summary>
    /// Whoever keeps the types.
    /// </summary>
    /// <returns>Their session.</returns>
    private DocumentWorld.Session Keeper() => Member(World.RegistrarA);

    /// <summary>
    /// Adds a template of the orders.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="text">The text.</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> AddAsync(string name, string text) => Keeper().SendAsync(new CreateDocumentTemplateCommand(BuiltInDocumentTypes.Order, name, Docx(text)));

    /// <summary>
    /// The templates of the orders as whoever keeps them sees them.
    /// </summary>
    /// <returns>The templates.</returns>
    private Task<IReadOnlyList<DocumentTemplateDto>> ManagedAsync() => Keeper().SendAsync(new ListManagedDocumentTemplatesQuery(BuiltInDocumentTypes.Order));
}
