using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Commands.UpdateDocument;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Commands.CreateDocumentType;
using ODC.Modules.Documents.DocumentTypes.Commands.DeleteDocumentType;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.DocumentTypes.Services;
using ODC.Modules.Documents.SavedRoutes.Commands.CreateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Commands.UpdateSavedRoute;
using ODC.Modules.Documents.SavedRoutes.Queries.ListSavedRoutes;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// Conditional stages through the real pipeline: a base route keeps them, a document goes along the stages it meets, and whoever is
/// skipped is neither asked nor told. In every test signer A approves only a sum above 100 000 and signer A2 signs always.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ConditionalStageTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The condition of the first stage.
    /// </summary>
    private static readonly StageCondition Large = new("sum", StageConditionOperator.GreaterThan, ["100000"], string.Empty, []);

    [Fact]
    public async Task A_base_route_keeps_its_conditions_and_its_type()
    {
        var type = await TypeAsync();
        var id = await SaveRouteAsync(type);

        var route = Assert.Single(await Member(World.AuthorA).SendAsync(new ListSavedRoutesQuery()));
        Assert.Equal(type, route.ForTypeId);
        var condition = Assert.Single(route.Stages[0].Conditions);
        Assert.Equal(("sum", "Сума", StageConditionOperator.GreaterThan, "100000"), (condition.Field, condition.Label, condition.Operator, Assert.Single(condition.Values)));
        Assert.Empty(route.Stages[1].Conditions);

        // The same people without the condition: only the condition changes.
        var plain = RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve));
        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateSavedRouteCommand(id, "Рахунки", true, Cades, [plain, Route()[1]], type))).IsSuccess);
        Assert.All(Assert.Single(await Member(World.AuthorA).SendAsync(new ListSavedRoutesQuery())).Stages, static s => Assert.Empty(s.Conditions));
    }

    [Fact]
    public async Task A_condition_needs_a_base_route_and_a_field_of_its_type()
    {
        var type = await TypeAsync();

        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: false, Large)).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(null, isShared: true, Large)).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(Guid.NewGuid(), isShared: true, Large)).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: true, Large with { Field = "gone" })).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: true, Large with { Field = "note", Operator = StageConditionOperator.Equal })).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: true, Large with { Field = StageConditions.AmountField })).Failure());
        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: true, new StageCondition(StageConditions.UnitField, StageConditionOperator.Equal, [Guid.NewGuid().ToString()], string.Empty, []))).Failure());

        // The unit and the type of the document need no type of the route.
        (await SaveAsync(null, isShared: true, new StageCondition(StageConditions.UnitField, StageConditionOperator.Equal, [World.World.AHr.Id.ToString()], string.Empty, []))).Ok();
        var named = Assert.Single(await Member(World.AuthorA).SendAsync(new ListSavedRoutesQuery())).Stages[0].Conditions;
        Assert.Equal(World.World.AHr.Name, Assert.Single(Assert.Single(named).Names));
    }

    [Fact]
    public async Task A_skipped_stage_reaches_nobody_and_everybody_who_works_here_sees_why()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);

        var id = (await Member(World.AuthorA).SendAsync(Bill(type, "80000", submit: true))).Ok();

        var card = await ReadAsync(id);
        Assert.Equal(World.SignerA2.Id, Assert.Single(card.Participants()).UserId);
        var skipped = Assert.Single(card.SkippedStages);
        Assert.Equal((1, World.SignerA.FullName), (skipped.Number, Assert.Single(skipped.Places).Name));
        Assert.Equal("80000", Assert.Single(skipped.Reasons).Seen);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetDocumentQuery(id))).Failure());
        Assert.DoesNotContain(World.NotificationEvents.Received, r => r.UserId == World.SignerA.Id);
        Assert.Contains(World.Audit.Entries, e => e.Action == AuditActions.DocumentCreated && e.Details?.Contains("пропущено етапи: 1", StringComparison.Ordinal) == true);

        var history = (await Member(World.SignerA2).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        var told = Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.StageSkipped);
        Assert.Contains("≤", told.Note, StringComparison.Ordinal);

        // A guest on the route is told nothing of the rules of the organization.
        Assert.Empty((await Guest(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Ok().SkippedStages);
        Assert.DoesNotContain((await Guest(World.SignerA2).SendAsync(new GetDocumentHistoryQuery(id))).Ok().Events, static e => e.Type == DocumentHistoryEventType.StageSkipped);
    }

    [Fact]
    public async Task A_met_condition_keeps_the_stage()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);

        var id = (await Member(World.AuthorA).SendAsync(Bill(type, "100000.01", submit: true))).Ok();

        var card = await ReadAsync(id);
        Assert.Equal([World.SignerA.Id, World.SignerA2.Id], card.Participants().Select(static p => p.UserId));
        Assert.Empty(card.SkippedStages);
        Assert.Single(card.Stages[0].Conditions);
    }

    [Fact]
    public async Task A_draft_keeps_the_whole_route_and_is_decided_when_it_is_sent_from_the_card()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);
        var id = (await Member(World.AuthorA).SendAsync(Bill(type, "5", submit: false))).Ok();
        Assert.Equal(2, (await ReadAsync(id)).Stages.Count);

        Assert.True((await SendAsync(id)).IsSuccess);

        Assert.Single((await ReadAsync(id)).Stages);
        Assert.Contains(World.Audit.Entries, e => e.Action == AuditActions.DocumentSubmitted && e.Details?.Contains("пропущено етапи: 1", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task An_empty_field_of_a_condition_is_named_when_the_document_is_sent()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);

        var refused = await Member(World.AuthorA).SendAsync(Bill(type, null, submit: true));
        Assert.Contains("«Сума»", refused.Error!.Message, StringComparison.Ordinal);

        var id = (await Member(World.AuthorA).SendAsync(Bill(type, null, submit: false))).Ok();
        Assert.Equal(ErrorType.Validation, (await SendAsync(id)).Failure());
        Assert.Equal(DocumentStatus.Draft, (await ReadAsync(id)).Status);
    }

    [Fact]
    public async Task A_condition_no_base_route_has_is_refused_and_one_taken_off_always_includes_the_stage()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);
        var own = Route()[0] with { Conditions = [Large with { Values = ["1"] }] };
        Assert.Equal(RouteConditions.UnknownCode, (await Member(World.AuthorA).SendAsync(Bill(type, "5", submit: false) with { Stages = [own, Route()[1]] })).Error?.Code);

        var always = Route()[0] with { Conditions = null };
        var id = (await Member(World.AuthorA).SendAsync(Bill(type, "5", submit: true) with { Stages = [always, Route()[1]] })).Ok();
        Assert.Equal(2, (await ReadAsync(id)).Stages.Count);
    }

    [Fact]
    public async Task A_corrected_document_is_decided_anew_and_shows_what_was_sent_until_then()
    {
        var type = await TypeAsync();
        await SaveRouteAsync(type);
        var id = (await Member(World.AuthorA).SendAsync(Bill(type, "5", submit: true))).Ok();
        await RefuseAsync(id, World.SignerA2);

        // The author gets the skipped stage back with its condition.
        var edited = (await Member(World.AuthorA).SendAsync(new GetDocumentForEditQuery(id))).Ok();
        Assert.Equal(2, edited.Stages.Count);
        Assert.Single(edited.Stages[0].Conditions);

        Assert.True((await Member(World.AuthorA).SendAsync(await ChangeAsync(id, type, "200000", submit: false))).IsSuccess);
        Assert.Single((await Member(World.SignerA2).SendAsync(new GetDocumentQuery(id))).Ok().SkippedStages);

        Assert.True((await SendAsync(id)).IsSuccess);
        var card = await ReadAsync(id);
        Assert.Equal(2, card.Stages.Count);
        Assert.Empty(card.SkippedStages);

        Assert.True((await Member(World.SignerA).SendAsync(new DeclineApprovalCommand(id, card.SubmittedAt!.Value, "Невірна сума"))).IsSuccess);
        Assert.True((await Member(World.AuthorA).SendAsync(await ChangeAsync(id, type, "7", submit: true))).IsSuccess);
        Assert.Equal("7", Assert.Single(Assert.Single((await ReadAsync(id)).SkippedStages).Reasons).Seen);
    }

    [Fact]
    public async Task A_type_a_base_route_names_is_not_deleted_until_the_route_lets_it_go()
    {
        var type = await TypeAsync();
        var written = await SaveRouteAsync(type);
        await RefusedDeletionAsync(type);

        // Written for any document now, but one stage asks for the type itself.
        var asks = new StageCondition(StageConditions.TypeField, StageConditionOperator.In, [BuiltInDocumentTypes.Order.ToString(), type.ToString()], string.Empty, []);
        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateSavedRouteCommand(written, "Рахунки", true, Cades, [Route()[0] with { Conditions = [asks] }, Route()[1]]))).IsSuccess);
        await RefusedDeletionAsync(type);

        // Taken back to a personal route it names no type.
        Assert.True((await Member(World.RegistrarA).SendAsync(new UpdateSavedRouteCommand(written, "Рахунки", false, Cades, [Route()[1]], type))).IsSuccess);
        Assert.True((await Member(World.RegistrarA).SendAsync(new DeleteDocumentTypeCommand(type))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await SaveAsync(type, isShared: true, Large)).Failure());
    }

    [Fact]
    public async Task A_contract_whose_amount_is_not_known_yet_goes_along_the_whole_route()
    {
        var condition = new StageCondition(StageConditions.AmountField, StageConditionOperator.GreaterThan, ["100000"], string.Empty, []);
        (await SaveAsync(BuiltInDocumentTypes.Contract, isShared: true, condition)).Ok();
        RouteStage[] stages = [Route()[0] with { Conditions = [condition] }, Route()[1]];

        var id = (await Member(World.AuthorA).SendAsync(Bill(BuiltInDocumentTypes.Contract, null, submit: true) with { Stages = stages })).Ok();

        Assert.Equal(2, (await ReadAsync(id)).Stages.Count);
    }

    /// <summary>
    /// The own fields of a bill.
    /// </summary>
    /// <param name="sum">The sum, if it is filled in.</param>
    /// <returns>The fields.</returns>
    private static DocumentFieldInput[] Fields(string? sum) => sum is null ? [] : [new DocumentFieldInput("sum", sum)];

    /// <summary>
    /// The route of the tests.
    /// </summary>
    /// <returns>The stages.</returns>
    private RouteStage[] Route()
        => [RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve)) with { Conditions = [Large] }, RouteOf.Stage((World.SignerA2.Id, ParticipantRole.Sign))];

    /// <summary>
    /// Adds the type of the bills: a sum and a note.
    /// </summary>
    /// <returns>The type.</returns>
    private async Task<Guid> TypeAsync()
    {
        DocumentFieldDefinition[] fields =
        [
            new("sum", "Сума", DocumentFieldKind.Number, false, null, []),
            new("note", "Примітка", DocumentFieldKind.Text, false, 50, []),
        ];
        return (await Member(World.RegistrarA).SendAsync(new CreateDocumentTypeCommand("bill", "Рахунок", new(null, 200, true, null, false, null, fields)))).Ok();
    }

    /// <summary>
    /// Tries to delete a type one base route names.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>A task.</returns>
    private async Task RefusedDeletionAsync(Guid type)
    {
        var refused = await Member(World.RegistrarA).SendAsync(new DeleteDocumentTypeCommand(type));
        Assert.Equal(DocumentTypeService.InRouteErrorCode, refused.Error?.Code);
        Assert.Contains("(кількість: 1)", refused.Error?.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Рахунки", refused.Error?.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// Saves the route of the tests as a base route.
    /// </summary>
    /// <param name="type">The type it is written for.</param>
    /// <returns>The route.</returns>
    private async Task<Guid> SaveRouteAsync(Guid type) => (await SaveAsync(type, isShared: true, Large)).Ok();

    /// <summary>
    /// Saves a route whose first stage has a condition.
    /// </summary>
    /// <param name="type">The type it is written for.</param>
    /// <param name="isShared">Whether it is a base route.</param>
    /// <param name="condition">The condition.</param>
    /// <returns>The answer.</returns>
    private Task<Result<Guid>> SaveAsync(Guid? type, bool isShared, StageCondition condition)
        => Member(World.RegistrarA).SendAsync(new CreateSavedRouteCommand("Рахунки", isShared, Cades, [Route()[0] with { Conditions = [condition] }, Route()[1]], type));

    /// <summary>
    /// The command that creates a bill.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="sum">The sum, if it is filled in.</param>
    /// <param name="submit">Whether to send it at once.</param>
    /// <returns>The command.</returns>
    private CreateDocumentCommand Bill(Guid type, string? sum, bool submit)
        => Create([World.SignerA], submit) with { DocumentTypeId = type, Stages = Route(), Fields = Fields(sum) };

    /// <summary>
    /// The command that corrects a bill.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="type">The type.</param>
    /// <param name="sum">The sum.</param>
    /// <param name="submit">Whether to send it at once.</param>
    /// <returns>The command.</returns>
    private async Task<UpdateDocumentCommand> ChangeAsync(Guid id, Guid type, string sum, bool submit)
        => (await DocumentChange.OfAsync(id, World, type)) with { Stages = Route(), Fields = Fields(sum), Submit = submit };

    /// <summary>
    /// Sends a document from its card.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The answer.</returns>
    private async Task<Result> SendAsync(Guid id) => await Member(World.AuthorA).SendAsync(await SendingAsync(id));

    /// <summary>
    /// Reads the card as the author.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <returns>The card.</returns>
    private async Task<DocumentDetailsDto> ReadAsync(Guid id) => (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok();
}
