using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.UpdateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Dtos;
using ODC.Modules.Documents.DocumentTypes.Queries.ListDocumentTypes;
using ODC.Modules.Documents.DocumentTypes.Queries.ListManagedDocumentTypes;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.DocumentTypes;

/// <summary>
/// The types of documents of an organization: who keeps them, what is refused, and what their documents have.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentTypeTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The settings of an ordinary type.
    /// </summary>
    private static readonly DocumentTypeSettings Plain = new(null, 200, true, null, false, null, []);

    /// <summary>
    /// A required text.
    /// </summary>
    private static readonly DocumentFieldDefinition Partner = new("partner", "Контрагент", DocumentFieldKind.Text, true, 50, []);

    [Fact]
    public async Task The_built_in_types_are_there_in_their_order_and_translated()
    {
        var types = await Member(World.AuthorA).SendAsync(new ListDocumentTypesQuery());

        Assert.Equal(BuiltInDocumentTypes.All.Select(static t => t.Id), types.Select(static t => t.Id));
        Assert.Equal("Наказ", types[0].Name);
        Assert.All(types, static t => Assert.True(t.IsActive));
    }

    [Fact]
    public async Task A_type_is_added_changed_and_deleted_and_every_step_is_audited()
    {
        var id = (await CreateTypeAsync("invoice", "Рахунок")).Ok();
        var type = await FindAsync(id);
        Assert.Equal(("INVOICE", "Рахунок", "{yyyy}/{n}", false, true), (type.Code, type.Name, type.NumberTemplate, type.IsBuiltIn, type.CanDelete));

        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(id, "Рахунок-фактура", Plain with { Description = "Оплата", Fields = [Partner], RequiresSignedResolutions = true }))).IsSuccess);
        type = await FindAsync(id);
        Assert.Equal(("Рахунок-фактура", "Оплата", true), (type.Name, type.Description, type.RequiresSignedResolutions));
        Assert.Equal("partner", Assert.Single(type.Fields).Key);

        Assert.True((await Keeper().SendAsync(new DeleteDocumentTypeCommand(id))).IsSuccess);
        Assert.DoesNotContain(await Keeper().SendAsync(new ListManagedDocumentTypesQuery()), t => t.Id == id);
        Assert.Equal(
            [AuditActions.DocumentTypeCreated, AuditActions.DocumentTypeUpdated, AuditActions.DocumentTypeDeleted],
            World.Audit.Actions().Where(static a => a.StartsWith("documents.type-", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task The_signs_of_a_type_are_kept_and_a_built_in_one_offers_its_own()
    {
        var id = (await CreateTypeAsync("invoice", "Рахунок", Plain with { Signs = [new TypeSign("до сплати", TypeSignPlace.Anywhere, 2)] })).Ok();

        Assert.Equal("до сплати", Assert.Single((await FindAsync(id)).Signs!).Text);
        var order = await FindAsync(BuiltInDocumentTypes.Order);
        Assert.Null(order.Signs);
        Assert.NotEmpty(order.DefaultSigns);
    }

    [Fact]
    public async Task Only_the_permission_keeps_the_types()
    {
        var author = Member(World.AuthorA);
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new CreateDocumentTypeCommand("invoice", "Рахунок", Plain))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new UpdateDocumentTypeCommand(BuiltInDocumentTypes.Memo, "Записка", Plain))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await author.SendAsync(new DeleteDocumentTypeCommand(BuiltInDocumentTypes.Memo))).Failure());
    }

    [Fact]
    public async Task A_code_or_a_name_is_taken_whatever_its_case()
    {
        (await CreateTypeAsync("invoice", "Рахунок")).Ok();

        Assert.Equal(DocumentTypeService.TakenErrorCode, (await CreateTypeAsync("INVOICE", "Інший")).Error?.Code);
        Assert.Equal(DocumentTypeService.TakenErrorCode, (await CreateTypeAsync("other-one", "рахунок")).Error?.Code);
        Assert.Equal(DocumentTypeService.TakenErrorCode, (await CreateTypeAsync("order2", "НАКАЗ")).Error?.Code);
        Assert.Equal(ErrorType.Validation, (await CreateTypeAsync("рахунок", "Інший")).Failure());
    }

    [Fact]
    public async Task A_type_of_documents_is_not_deleted_and_a_built_in_one_never()
    {
        var id = (await CreateTypeAsync("invoice", "Рахунок")).Ok();
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { DocumentTypeId = id })).Ok();

        Assert.Equal(DocumentTypeService.InUseErrorCode, (await Keeper().SendAsync(new DeleteDocumentTypeCommand(id))).Error?.Code);
        var type = await FindAsync(id);
        Assert.Equal((1, false), (type.DocumentsCount, type.CanDelete));
        Assert.Equal(ErrorType.Validation, (await Keeper().SendAsync(new DeleteDocumentTypeCommand(BuiltInDocumentTypes.Act))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new DeleteDocumentTypeCommand(Guid.NewGuid()))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Keeper().SendAsync(new UpdateDocumentTypeCommand(Guid.NewGuid(), "Рахунок", Plain))).Failure());
    }

    [Fact]
    public async Task The_type_a_corrected_document_was_sent_with_is_in_use_too()
    {
        var id = (await CreateTypeAsync("invoice", "Рахунок")).Ok();
        var document = (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: true) with { DocumentTypeId = id })).Ok();
        await RefuseAsync(document, World.SignerA);
        await CorrectAsync(document, "Службова записка", submit: false, World.SignerA);

        Assert.Equal((0, false), ((await FindAsync(id)).DocumentsCount, (await FindAsync(id)).CanDelete));
        Assert.Equal(DocumentTypeService.InUseErrorCode, (await Keeper().SendAsync(new DeleteDocumentTypeCommand(id))).Error?.Code);
    }

    [Fact]
    public async Task A_built_in_type_keeps_its_name_and_takes_everything_else()
    {
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(BuiltInDocumentTypes.Contract, "Угода", Plain with { IsActive = false, NumberTemplate = "Д-{yyyy}/{n}", HasOwnNumbers = true, Fields = [Partner] }))).IsSuccess);

        var type = await FindAsync(BuiltInDocumentTypes.Contract);
        Assert.Equal(("Contract", "Договір", false, "Д-{yyyy}/{n}", true, 1), (type.Code, type.Name, type.IsActive, type.NumberTemplate, type.HasOwnNumbers, type.Fields.Count));
    }

    [Fact]
    public async Task An_inactive_type_is_not_taken_anew_and_stays_on_the_documents_that_have_it()
    {
        var id = await RegisterAsync(submit: false, World.SignerA);
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(BuiltInDocumentTypes.Order, "Наказ", Plain with { IsActive = false }))).IsSuccess);

        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([World.SignerA]))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { DocumentTypeId = Guid.NewGuid() })).Failure());
        Assert.True((await Member(World.AuthorA).SendAsync(await DocumentChange.OfAsync(id, World, BuiltInDocumentTypes.Order))).IsSuccess);
    }

    [Fact]
    public async Task Two_types_never_give_the_same_numbers()
    {
        var own = Plain with { NumberTemplate = "Р-{yyyy}/{n}", HasOwnNumbers = true };
        (await CreateTypeAsync("invoice", "Рахунок", own)).Ok();

        Assert.Equal(DocumentTypeService.TemplateTakenErrorCode, (await CreateTypeAsync("bill", "Чек", own)).Error?.Code);
        Assert.Equal(DocumentTypeService.TemplateTakenErrorCode, (await CreateTypeAsync("bill", "Чек", own with { HasOwnNumbers = false })).Error?.Code);
        Assert.Equal(DocumentTypeService.TemplateTakenErrorCode, (await CreateTypeAsync("bill", "Чек", Plain with { HasOwnNumbers = true })).Error?.Code);
        (await CreateTypeAsync("bill", "Чек", own with { NumberTemplate = "{code}-{yyyy}/{n}" })).Ok();
        Assert.Equal(ErrorType.Validation, (await CreateTypeAsync("long", "Довгий", Plain with { NumberTemplate = new string('x', 30) + "{n}" })).Failure());
    }

    [Fact]
    public async Task The_default_route_is_a_base_route_of_the_organization()
    {
        var shared = (await Keeper().SendAsync(new CreateSavedRouteCommand("Базовий", true, Cades, RouteOf.Sequence(World.SignerA.Id)))).Ok();
        var personal = (await Keeper().SendAsync(new CreateSavedRouteCommand("Мій", false, Cades, RouteOf.Sequence(World.SignerA.Id)))).Ok();

        Assert.Equal(ErrorType.Validation, (await CreateTypeAsync("invoice", "Рахунок", Plain with { DefaultRouteId = personal })).Failure());
        var id = (await CreateTypeAsync("invoice", "Рахунок", Plain with { DefaultRouteId = shared })).Ok();
        Assert.Equal(shared, (await Member(World.AuthorA).SendAsync(new ListDocumentTypesQuery())).Single(t => t.Id == id).DefaultRouteId);

        // The route goes away and the type stays without one.
        _ = await Dated.Database.ExecuteSqlAsync($"DELETE FROM saved_routes WHERE id = {shared}", Token);
        Assert.Null((await FindAsync(id)).DefaultRouteId);
    }

    [Fact]
    public async Task The_fields_of_a_document_follow_its_type_and_its_label_at_the_save()
    {
        var type = (await CreateTypeAsync("invoice", "Рахунок", Plain with { Fields = [Partner] })).Ok();
        var refused = await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { DocumentTypeId = type });
        Assert.Equal((ErrorType.Validation, "Поле «Контрагент» є обов'язковим."), (refused.Failure(), refused.Error?.Message));
        Assert.Empty(World.Files.In("documents"));

        var id = (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: true) with { DocumentTypeId = type, Fields = [new("partner", "ТОВ «Мрія»")] })).Ok();
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(type, "Рахунок", Plain))).IsSuccess);

        var card = (await Member(World.SignerA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.Equal(("Контрагент", "ТОВ «Мрія»"), (Assert.Single(card.Fields).Label, card.Fields[0].Value));
        Assert.Equal((type, "Рахунок"), (card.Type.Id, card.Type.Name));
    }

    [Fact]
    public async Task A_signer_reads_the_fields_and_tags_they_were_sent_while_the_author_corrects_them()
    {
        var type = (await CreateTypeAsync("invoice", "Рахунок", Plain with { Fields = [Partner] })).Ok();
        var id = (await Member(World.AuthorA).SendAsync(Create([World.SignerA], submit: true) with { DocumentTypeId = type, Fields = [new("partner", "Перший")], Tags = ["оренда"] })).Ok();
        await RefuseAsync(id, World.SignerA);
        Assert.True((await Member(World.AuthorA).SendAsync((await DocumentChange.OfAsync(id, World, type)) with { Fields = [new("partner", "Другий")], Tags = ["таємний"] })).IsSuccess);

        var sent = (await Member(World.SignerA).SendAsync(new GetDocumentQuery(id))).Ok();
        var current = (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
        Assert.Equal(("Перший", "оренда"), (sent.Fields[0].Value, Assert.Single(sent.Tags)));
        Assert.Equal(("Другий", "таємний"), (current.Fields[0].Value, Assert.Single(current.Tags)));
    }

    [Fact]
    public async Task A_guest_reads_only_the_names_of_the_types_of_their_documents()
    {
        Assert.True((await Keeper().SendAsync(new UpdateDocumentTypeCommand(BuiltInDocumentTypes.Order, "Наказ", Plain with { Description = "Внутрішнє", Fields = [Partner with { IsRequired = false }] }))).IsSuccess);
        await RegisterAsync(submit: true, World.SignerB);

        var type = Assert.Single(await Guest(World.SignerB).SendAsync(new ListDocumentTypesQuery()));
        Assert.Equal((BuiltInDocumentTypes.Order, "Наказ"), (type.Id, type.Name));
        Assert.Null(type.Description);
        Assert.Empty(type.Fields);
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new CreateDocumentTypeCommand("guest", "Гостьовий", Plain))).Failure());
    }

    [Fact]
    public async Task Types_added_at_the_same_moment_never_pass_the_limit_together()
    {
        await FillAsync(Enumerable.Range(1, DocumentType.MaxTypes - 1 - BuiltInDocumentTypes.All.Count).Select(static i => new DocumentType($"T{i}", $"Вид {i}")));

        var results = await SendAtOnceAsync(World.RegistrarA, static i => new CreateDocumentTypeCommand($"N{i}", $"Новий вид {i}", Plain));

        AssertOneFits(results, "document_type_limit");
        Assert.Equal(DocumentType.MaxTypes, await World.Db.Set<DocumentType>().CountAsync(Token));
    }

    /// <summary>
    /// Whoever keeps the types.
    /// </summary>
    /// <returns>Their session.</returns>
    private DocumentWorld.Session Keeper() => Member(World.RegistrarA);

    /// <summary>
    /// Adds a type.
    /// </summary>
    /// <param name="code">The code.</param>
    /// <param name="name">The name.</param>
    /// <param name="settings">Everything else.</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> CreateTypeAsync(string code, string name, DocumentTypeSettings? settings = null)
        => Keeper().SendAsync(new CreateDocumentTypeCommand(code, name, settings ?? Plain));

    /// <summary>
    /// Reads a type as whoever keeps the types.
    /// </summary>
    /// <param name="id">The type.</param>
    /// <returns>What is kept of it.</returns>
    private async Task<DocumentTypeDto> FindAsync(Guid id)
        => (await Keeper().SendAsync(new ListManagedDocumentTypesQuery())).Single(t => t.Id == id);
}
