using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using ODC.Modules.Documents.CaseFiles.Commands.ApproveDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.CancelDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.ExecuteDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.LiftLegalHold;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceCaseFileHold;
using ODC.Modules.Documents.CaseFiles.Commands.PlaceDocumentHold;
using ODC.Modules.Documents.CaseFiles.Commands.PrepareDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.RefuseDestructionAct;
using ODC.Modules.Documents.CaseFiles.Commands.TransferCaseFile;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Queries.GetCaseInventory;
using ODC.Modules.Documents.CaseFiles.Queries.GetDestructionAct;
using ODC.Modules.Documents.CaseFiles.Queries.ListDestructionActs;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Annulment.Commands.StartAnnulment;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeleteDocument;
using ODC.Modules.Documents.Documents.Commands.RestoreDocument;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Persistence;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The destruction of documents through the pipeline: who may take part, what stops it, what goes and what stays, and
/// how it goes on after a failure.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DestructionTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task An_act_takes_only_closed_cases_whose_retention_is_over()
    {
        var open = await OpenCaseAsync(Details("01-01"));
        var recent = await OpenCaseAsync(Details("01-02", years: 5));
        var permanent = await OpenCaseAsync(Details("01-03", CaseRetentionKind.Permanent, null));
        await CloseAsync(recent);
        await CloseAsync(permanent);
        PassRetention();

        foreach (var id in new[] { open, recent, permanent })
        {
            Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null))).Failure());
        }

        Assert.Equal(ErrorType.NotFound, (await Member(Keeper).SendAsync(new PrepareDestructionActCommand([Guid.NewGuid()], null))).Failure());
        Assert.Empty(await Dated.DestructionActs.ToListAsync(Token));
    }

    [Fact]
    public async Task The_inventory_is_sorted_by_every_column_and_keeps_the_numbers_of_its_lines()
    {
        var id = await OpenCaseAsync();
        List<Guid> documents = [];
        foreach (var title in new[] { "Наказ", "Ялинка", "Акт" })
        {
            var document = await SignedAsync();
            await FileAsync(document, id);
            _ = await Dated.Documents.Where(d => d.Id == document).ExecuteUpdateAsync(s => s.SetProperty(static d => d.Title, title), Token);
            documents.Add(document);
            Pass(TimeSpan.FromMinutes(1));
        }

        Assert.Equal([1, 2, 3], await LinesAsync(Keeper, id, null));
        Assert.Equal([1, 2, 3], await LinesAsync(Keeper, id, "position"));
        Assert.Equal([3, 2, 1], await LinesAsync(Keeper, id, "position", descending: true));
        Assert.Equal([1, 2, 3], await LinesAsync(Keeper, id, "registered"));
        Assert.Equal([3, 2, 1], await LinesAsync(Keeper, id, "registered", descending: true));
        Assert.Equal([1, 2, 3], await LinesAsync(Keeper, id, "number"));
        Assert.Equal([3, 2, 1], await LinesAsync(Keeper, id, "number", descending: true));
        Assert.Equal([3, 1, 2], await LinesAsync(Keeper, id, "title"));
        Assert.Equal([2, 1, 3], await LinesAsync(Keeper, id, "title", descending: true));

        // The second page goes on with the same order and the same numbers.
        var paging = new PageRequest { Page = 2, PageSize = 2, SortBy = "title" };
        Assert.Equal(2, Assert.Single((await Member(Keeper).SendAsync(new GetCaseInventoryQuery(id, paging))).Ok().Items).Position);

        // Whoever is not told the titles gets one order both ways: it says nothing of them.
        var narrow = World.Person("narrow.a@example.com", "Руденко", "Роман", World.World.A, AddRole("narrow-keeper", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));
        Assert.Equal(await LinesAsync(narrow, id, "title"), await LinesAsync(narrow, id, "title", descending: true));

        // The records of the destroyed documents are sorted by the titles they keep, for whoever is told them.
        await CloseAsync(id);
        PassRetention();
        _ = await BeginAsync(id);
        Assert.Equal(documents.Count, await DestroyAsync());
        Assert.Equal([3, 1, 2], await LinesAsync(Keeper, id, "title"));
        Assert.Equal([2, 1, 3], await LinesAsync(Keeper, id, "title", descending: true));
        Assert.Equal(await LinesAsync(narrow, id, "title"), await LinesAsync(narrow, id, "title", descending: true));
    }

    [Fact]
    public async Task The_acts_are_sorted_by_every_column()
    {
        // One case with a document, two cases with two, one case with three.
        List<Guid> cases = [];
        foreach (var (index, documents) in new[] { ("01-01", 1), ("01-02", 1), ("01-03", 1), ("01-04", 3) })
        {
            var id = await OpenCaseAsync(Details(index));
            for (var number = 0; number < documents; number++)
            {
                await FileAsync(await SignedAsync(), id);
            }

            await CloseAsync(id);
            cases.Add(id);
        }

        PassRetention();
        _ = await PrepareAsync(cases[0]);
        Pass(TimeSpan.FromMinutes(1));
        var approved = await PrepareAsync(cases[1], cases[2]);
        Pass(TimeSpan.FromMinutes(1));
        var refused = await PrepareAsync(cases[3]);
        Assert.True((await Member(Expert).SendAsync(new ApproveDestructionActCommand(approved, DestructionApprover.Expert))).IsSuccess);
        Assert.True((await Member(Head).SendAsync(new RefuseDestructionActCommand(refused, "Ще потрібні"))).IsSuccess);

        Assert.Equal(["2028/3", "2028/2", "2028/1"], await SortedAsync(null));
        Assert.Equal(["2028/1", "2028/2", "2028/3"], await SortedAsync("name"));
        Assert.Equal(["2028/3", "2028/2", "2028/1"], await SortedAsync("name", descending: true));
        Assert.Equal(["2028/1", "2028/2", "2028/3"], await SortedAsync("prepared"));
        Assert.Equal(["2028/1", "2028/2", "2028/3"], await SortedAsync("documents"));
        Assert.Equal(["2028/3", "2028/2", "2028/1"], await SortedAsync("documents", descending: true));
        Assert.Equal("2028/2", (await SortedAsync("cases", descending: true))[0]);
        Assert.Equal("2028/2", (await SortedAsync("cases"))[^1]);
        Assert.Equal("2028/2", (await SortedAsync("approvals", descending: true))[0]);
        Assert.Equal("2028/3", (await SortedAsync("state", descending: true))[0]);
        Assert.Equal("2028/3", (await SortedAsync("state"))[^1]);
    }

    [Fact]
    public async Task The_signed_statements_of_the_resolutions_go_with_the_document()
    {
        var caseFile = await OpenCaseAsync();
        var id = await SignedAsync();
        await using (var db = World.OpenContext())
        {
            var now = World.Clock.Now;
            var resolution = new Resolution(id, null, Head.Id, "Підготувати відповідь", null, true, [new ResolutionPerson(World.ReaderA.Id, ResolutionPart.Responsible)], now, requiresSignature: true);
            db.Resolutions.Add(resolution);
            db.ResolutionSignatures.Add(resolution.Sign(new SignedResolutionStatement([1], [2], "КНЕДП «Тест»", "serial-1"), now, null));
            db.ResolutionControlChanges.Add(resolution.SetControl(false, "Питання вирішено", Head.Id, now)!);
            resolution.Cancel("Уже не потрібно", Head.Id, now);
            await db.SaveChangesAsync(Token);
        }

        await FileAsync(id, caseFile);
        await CloseAsync(caseFile);
        PassRetention();
        _ = await BeginAsync(caseFile);
        Assert.Equal(1, await DestroyAsync());

        await using var after = World.OpenContext();
        Assert.Equal((0, 0, 0), (await after.Resolutions.CountAsync(Token), await after.ResolutionSignatures.CountAsync(Token), await after.ResolutionControlChanges.CountAsync(Token)));
    }

    [Fact]
    public async Task A_case_is_in_one_act_at_a_time_and_free_again_after_a_refusal_or_a_cancellation()
    {
        var (id, _) = await ExpiredAsync();
        var first = await PrepareAsync(id);
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null))).Failure());
        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new TransferCaseFileCommand(id))).Failure());

        Assert.True((await Member(Expert).SendAsync(new RefuseDestructionActCommand(first, "Ще потрібні"))).IsSuccess);
        var second = await PrepareAsync(id);
        Assert.True((await Member(Keeper).SendAsync(new CancelDestructionActCommand(second))).IsSuccess);
        _ = await PrepareAsync(id);
    }

    [Fact]
    public async Task Nobody_approves_twice_or_an_act_of_their_own_and_a_keeper_not_as_the_head()
    {
        var (id, _) = await ExpiredAsync();
        var act = await PrepareAsync(id);

        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Expert))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(Expert).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).Failure());
        Assert.True((await Member(Head).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Expert))).IsSuccess);
        Assert.Equal(ErrorType.Validation, (await Member(Head).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).Failure());
        Assert.Equal(DestructionActState.Pending, (await Member(Keeper).SendAsync(new GetDestructionActQuery(act))).Ok().State);
    }

    [Fact]
    public async Task Approving_carrying_out_and_lifting_a_hold_ask_for_a_fresh_confirmation()
    {
        var (id, _) = await ExpiredAsync();
        var act = await PrepareAsync(id);
        var head = Member(Head);
        ((ScriptedStepUp)head.Get<IStepUp>()).Confirmed = false;

        Assert.Equal("step_up_required", (await head.SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).Error?.Code);
        Assert.Equal("step_up_required", (await head.SendAsync(new ExecuteDestructionActCommand(act, FirstAct))).Error?.Code);
        Assert.Equal("step_up_required", (await head.SendAsync(new LiftLegalHoldCommand(Guid.NewGuid()))).Error?.Code);
    }

    [Fact]
    public async Task The_act_of_annulment_outlives_the_destroyed_document_and_goes_to_the_archive_by_itself()
    {
        var caseFile = await OpenCaseAsync();
        var id = await SignedAsync();
        var act = (await Member(World.AuthorA).SendAsync(new StartAnnulmentCommand(id, "Сторони домовилися інакше."))).Ok();
        World.Db.ChangeTracker.Clear();
        _ = (await SignAsync(World.SignerA, act)).Ok();
        await FileAsync(id, caseFile);
        await CloseAsync(caseFile);
        PassRetention();
        _ = await BeginAsync(caseFile);
        Assert.Equal(1, await DestroyAsync());

        // It stays an act: it tells that the parties agreed, and cannot be annulled itself.
        var card = (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(act))).Ok();
        Assert.Equal(((Guid?)null, (string?)null, true), (card.Annuls!.Id, card.Annuls.RegistrationNumber, card.Annuls.IsAnnulled));
        Assert.Equal((true, false), (card.Actions.CanArchive, card.Actions.CanAnnul));
        Assert.False((await Member(World.AuthorA).SendAsync(new StartAnnulmentCommand(act, "Ще раз"))).IsSuccess);

        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(act, DocumentStatus.Archived))).IsSuccess);
        Assert.True((await Member(World.AuthorA).SendAsync(new RestoreDocumentCommand(act))).IsSuccess);
    }

    [Fact]
    public async Task An_act_of_another_organization_is_not_there()
    {
        var (id, _) = await ExpiredAsync();
        var act = await PrepareAsync(id);
        var stranger = World.Person("head.b@example.com", "Савченко", "Світлана", World.World.B, HeadRole);

        Assert.Equal(ErrorType.NotFound, (await Member(stranger).SendAsync(new GetDestructionActQuery(act))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(stranger).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).Failure());
        Assert.Equal(ErrorType.NotFound, (await Member(stranger).SendAsync(new CancelDestructionActCommand(act))).Failure());
    }

    [Fact]
    public async Task A_hold_on_a_case_or_on_one_document_stops_every_step()
    {
        var (id, documents) = await ExpiredAsync(count: 2);
        Assert.True((await Member(Head).SendAsync(new PlaceCaseFileHoldCommand(id, "Перевірка"))).IsSuccess);
        Assert.Equal(LegalHolds.HeldCode, (await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null))).Error?.Code);
        await LiftAsync();

        var act = await PrepareAsync(id);
        Assert.True((await Member(Expert).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Expert))).IsSuccess);
        Assert.True((await Member(Head).SendAsync(new PlaceDocumentHoldCommand(documents[1], "Судова справа"))).IsSuccess);
        Assert.Equal(LegalHolds.HeldCode, (await Member(Head).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).Error?.Code);
        await LiftAsync();

        Assert.True((await Member(Head).SendAsync(new ApproveDestructionActCommand(act, DestructionApprover.Head))).IsSuccess);
        Assert.True((await Member(Head).SendAsync(new PlaceDocumentHoldCommand(documents[0], "Судова справа"))).IsSuccess);
        Assert.Equal(LegalHolds.HeldCode, (await Member(Keeper).SendAsync(new ExecuteDestructionActCommand(act, FirstAct))).Error?.Code);
        Assert.Equal(0, await DestroyAsync());
        Assert.Equal(2, await Dated.Documents.CountAsync(d => d.CaseFileId == id, Token));
    }

    [Fact]
    public async Task A_hold_placed_past_every_check_still_keeps_the_documents()
    {
        // As if a hold were written beside the cabinet's rules once the act was under way.
        var (id, documents) = await ExpiredAsync();
        _ = await BeginAsync(id);
        Dated.LegalHolds.Add(new LegalHold(null, documents[0], "Судова справа", Head.Id, World.Clock.Now));
        await Dated.SaveChangesAsync(Token);

        Assert.Equal(0, await DestroyAsync());
        Assert.True(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == documents[0], Token));
        Assert.Empty(World.Files.Deleted);
    }

    [Fact]
    public async Task The_wrong_number_or_the_expert_begins_nothing()
    {
        var (id, _) = await ExpiredAsync();
        var act = await PrepareAsync(id);
        await ApproveAsync(act);

        Assert.Equal(ErrorType.Validation, (await Member(Keeper).SendAsync(new ExecuteDestructionActCommand(act, "2028/2"))).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(Expert).SendAsync(new ExecuteDestructionActCommand(act, FirstAct))).Failure());
        Assert.Equal(CaseFileState.Closed, (await CaseAsync(id)).State);
        Assert.Equal(0, await DestroyAsync());
    }

    [Fact]
    public async Task The_documents_and_their_files_go_and_the_record_the_act_and_the_case_stay()
    {
        var caseFile = await OpenCaseAsync();
        var destroyed = await SignedAsync();
        var left = await RegisterAsync(submit: false, World.SignerA);
        Assert.True((await Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(left, destroyed, DocumentLinkKind.Related))).IsSuccess);
        var file = await KeyAsync(destroyed);
        var signature = await Dated.DocumentSignatures.Where(s => s.DocumentId == destroyed).Select(static s => s.File.StorageKey).SingleAsync(Token);
        var other = await KeyAsync(left);
        await FileAsync(destroyed, caseFile);
        await CloseAsync(caseFile);
        PassRetention();
        var act = await BeginAsync(caseFile);

        Assert.Equal(1, await DestroyAsync());

        Assert.False(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == destroyed, Token));
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(destroyed))).Failure());
        Assert.DoesNotContain(file, World.Files.Stored.Keys);
        Assert.DoesNotContain(signature, World.Files.Stored.Keys);
        Assert.Contains(other, World.Files.Stored.Keys);
        Assert.Empty(await Dated.DestroyedFiles.AsNoTracking().ToListAsync(Token));

        Assert.Equal(CaseFileState.Destroyed, (await CaseAsync(caseFile)).State);
        Assert.Equal(DestructionActState.Executed, (await Member(Keeper).SendAsync(new GetDestructionActQuery(act))).Ok().State);
        var line = Assert.Single((await Member(Keeper).SendAsync(new GetCaseInventoryQuery(caseFile, new PageRequest()))).Ok().Items);
        Assert.Equal((null, "Наказ про відпустки", FirstAct), (line.DocumentId, line.Title, line.ActName));
        Assert.NotNull(line.FileSha256);

        // Nobody is on the route of a destroyed document any more: only whoever sees the unit's documents is told of it.
        var links = (await Member(Keeper).SendAsync(new ListDocumentLinksQuery(left))).Ok();
        var kept = Assert.Single(links.Destroyed);
        Assert.Equal(("Наказ про відпустки", FirstAct, DocumentLinkKind.Related, false), (kept.Title, kept.ActName, kept.Kind, kept.IsIncoming));
        Assert.NotEqual(destroyed, kept.Id);
        Assert.Empty((await Member(World.AuthorA).SendAsync(new ListDocumentLinksQuery(left))).Ok().Destroyed);
        Assert.Contains(AuditActions.CaseFileDestroyed, World.Audit.Actions());
        Assert.Contains(AuditActions.DestructionActExecuted, World.Audit.Actions());

        Assert.Equal(0, await DestroyAsync());
    }

    [Fact]
    public async Task A_file_that_cannot_be_deleted_keeps_the_act_open_until_the_next_round()
    {
        var (id, documents) = await ExpiredAsync(count: 2);
        var stubborn = await KeyAsync(documents[1]);
        var act = await BeginAsync(id);
        World.Files.RefusesToDelete = key => key == stubborn;

        Assert.Equal(2, await DestroyAsync());
        Assert.Equal(stubborn, (await Dated.DestroyedFiles.AsNoTracking().SingleAsync(Token)).StorageKey);
        Assert.Equal(CaseFileState.Destroying, (await CaseAsync(id)).State);
        Assert.Equal(DestructionActState.Executing, (await Member(Keeper).SendAsync(new GetDestructionActQuery(act))).Ok().State);

        World.Files.RefusesToDelete = null;
        Assert.Equal(0, await DestroyAsync());
        Assert.DoesNotContain(stubborn, World.Files.Stored.Keys);
        Assert.Equal(DestructionActState.Executed, (await Member(Keeper).SendAsync(new GetDestructionActQuery(act))).Ok().State);
    }

    [Fact]
    public async Task A_signed_document_is_deleted_in_no_other_way()
    {
        var id = await SignedAsync();

        foreach (var person in new[] { World.AuthorA, World.RegistrarA })
        {
            Assert.False((await Member(person).SendAsync(new DeleteDocumentCommand(id))).IsSuccess);
        }

        Assert.True(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == id, Token));
    }

    [Fact]
    public async Task A_contract_still_in_force_is_not_put_into_an_act()
    {
        // Review R5-E03: the period of the case is over, the contract in it ends in 2036.
        var (id, documents) = await ExpiredAsync();
        var values = new ContractTermValues(
            "12-К", new DateOnly(2026, 1, 1), "Постачання паперу", 1000m, "UAH", true, new DateOnly(2026, 1, 1), new DateOnly(2036, 12, 31), ContractProlongation.None, null, null, null, null, null);
        Dated.ContractTerms.Add(new ContractTerms(documents[0], values, World.Clock.Now));
        await Dated.SaveChangesAsync(Token);
        _ = await Dated.Set<DocumentType>().ExecuteUpdateAsync(static s => s.SetProperty(static t => t.IsContract, true), Token);

        var prepared = await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null));

        Assert.Equal((ErrorType.Conflict, CaseFileDesk.ContractInForceCode), (prepared.Error?.Type, prepared.Error?.Code));

        // Terms left from a former type keep nothing: nobody could see or close them (review R5-F04).
        _ = await Dated.Set<DocumentType>().ExecuteUpdateAsync(static s => s.SetProperty(static t => t.IsContract, false), Token);
        var former = (await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null))).Ok();
        Assert.True((await Member(Keeper).SendAsync(new CancelDestructionActCommand(former))).IsSuccess);
        _ = await Dated.Set<DocumentType>().ExecuteUpdateAsync(static s => s.SetProperty(static t => t.IsContract, true), Token);

        // Once the term is over nothing keeps the case.
        _ = await Dated.ContractTerms.ExecuteUpdateAsync(static s => s.SetProperty(static t => t.EndsOn, (DateOnly?)new DateOnly(2027, 12, 31)), Token);
        Assert.True((await Member(Keeper).SendAsync(new PrepareDestructionActCommand([id], null))).IsSuccess);
    }

    [Fact]
    public async Task An_act_that_stopped_keeps_no_other_act_waiting()
    {
        // Review R5-E07: the first act met a hold, and every act after it waited.
        var first = await OpenCaseAsync();
        var held = await SignedAsync();
        await FileAsync(held, first);
        await CloseAsync(first);
        var second = await OpenCaseAsync(Details("01-06"));
        var free = await SignedAsync();
        await FileAsync(free, second);
        await CloseAsync(second);
        PassRetention();
        _ = await BeginAsync(first);
        Pass(TimeSpan.FromMinutes(1));
        var act = await PrepareAsync(second);
        await ApproveAsync(act);
        Assert.True((await Member(Keeper).SendAsync(new ExecuteDestructionActCommand(act, "2028/2"))).IsSuccess);
        Dated.LegalHolds.Add(new LegalHold(null, held, "Судова справа", Head.Id, World.Clock.Now));
        await Dated.SaveChangesAsync(Token);

        Assert.Equal(1, await DestroyAsync());

        Assert.True(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == held, Token));
        Assert.False(await Dated.Documents.AsNoTracking().AnyAsync(d => d.Id == free, Token), "The second act waits for the first one.");
    }

    [Fact]
    public async Task An_act_under_way_for_more_than_a_day_degrades_the_readiness_of_every_process()
    {
        var (id, documents) = await ExpiredAsync();
        _ = await BeginAsync(id);
        Dated.LegalHolds.Add(new LegalHold(null, documents[0], "Судова справа", Head.Id, World.Clock.Now));
        await Dated.SaveChangesAsync(Token);
        Assert.Equal(0, await DestroyAsync());
        await using var services = new ServiceCollection().AddScoped<OrganizationContext>().AddScoped(_ => World.OpenContext()).BuildServiceProvider();
        var check = new DestructionHealthCheck(
            new DestructionAlerts(),
            Member(Keeper).Get<OrganizationRegistry>(),
            new OrganizationScopes(services.GetRequiredService<IServiceScopeFactory>(), new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance),
            World.Clock,
            NullLogger<DestructionHealthCheck>.Instance);

        Pass(DestructionHealthCheck.Longest);
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
        Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);

        // The hold is lifted, and the next round ends the act.
        await LiftAsync();
        Assert.Equal(1, await DestroyAsync());
        Pass(TimeSpan.FromMinutes(1));
        Assert.Equal(HealthStatus.Healthy, (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status);
    }

    /// <summary>
    /// The numbers of the lines of an inventory in an order.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="caseFile">The case.</param>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the order is reversed.</param>
    /// <returns>The numbers.</returns>
    private async Task<List<int>> LinesAsync(User user, Guid caseFile, string? key, bool descending = false)
    {
        var paging = new PageRequest { SortBy = key, Descending = descending };
        return [.. (await Member(user).SendAsync(new GetCaseInventoryQuery(caseFile, paging))).Ok().Items.Select(static i => i.Position)];
    }

    /// <summary>
    /// The names of the acts in an order.
    /// </summary>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <returns>The names.</returns>
    private async Task<List<string>> SortedAsync(string? key, bool descending = false)
        => [.. (await Member(Keeper).SendAsync(new ListDestructionActsQuery { SortBy = key, Descending = descending })).Items.Select(static a => a.Name)];

    /// <summary>
    /// Lifts the one hold in force, as the head.
    /// </summary>
    /// <returns>A task.</returns>
    private async Task LiftAsync()
    {
        var hold = await Dated.LegalHolds.AsNoTracking().Where(static h => h.LiftedAt == null).Select(static h => h.Id).SingleAsync(Token);
        Assert.True((await Member(Head).SendAsync(new LiftLegalHoldCommand(hold))).IsSuccess);
    }
}
