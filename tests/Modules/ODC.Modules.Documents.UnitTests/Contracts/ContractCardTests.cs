using ODC.Modules.Documents.Documents.Commands.CreateDocument;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Contracts.Commands.CompleteContract;
using ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;
using ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.History.Dtos;
using ODC.Modules.Documents.Documents.History.Queries.GetDocumentHistory;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The card of a contract through the pipeline: who fills it in, changes and closes it at which moment, what a supplementary
/// agreement brings, and who reads what.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ContractCardTests(PostgresDatabase database) : ContractTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The day of the tests.
    /// </summary>
    private static readonly DateOnly Today = new(2026, 10, 21);

    [Fact]
    public async Task The_author_fills_the_card_in_until_the_document_is_sent()
    {
        var id = await DraftAsync();
        var empty = await CardAsync(World.AuthorA, id);
        Assert.Null(empty.Terms);
        Assert.Null(empty.State);
        Assert.Equal((true, false), (empty.CanEdit, empty.CanClose));
        Assert.True((await GetAsync(World.AuthorA, id)).IsContract);

        Assert.True((await SetAsync(World.AuthorA, id, Terms with { ResponsibleId = World.ReaderA.Id })).IsSuccess);
        Pass(TimeSpan.FromMinutes(1));
        Assert.True((await SetAsync(World.AuthorA, id, Terms with { ResponsibleId = World.ReaderA.Id, Amount = 1200m })).IsSuccess);

        var card = await CardAsync(World.AuthorA, id);
        Assert.Equal((ContractState.Draft, 1200m, World.ReaderA.Id), (card.State!.Value, card.Terms!.Amount!.Value, card.Terms.Responsible!.Id));
        Assert.Empty(card.Changes);
        Assert.Equal(
            [AuditActions.ContractTermsSet, AuditActions.ContractTermsChanged],
            World.Audit.Actions().Where(static a => a.StartsWith("contracts.", StringComparison.Ordinal)));

        // A draft that names somebody opens nothing to them.
        Assert.False((await Member(World.ReaderA).SendAsync(new GetContractQuery(id))).IsSuccess);
        await CompleteAsync(id);
        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.AuthorA, id, Terms)).Error!.Type);
    }

    [Fact]
    public async Task Only_a_document_of_a_contract_type_has_a_card()
    {
        var memo = await DraftAsync("Записка", BuiltInDocumentTypes.Memo);

        Assert.False((await GetAsync(World.AuthorA, memo)).IsContract);
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new GetContractQuery(memo))).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await Member(World.AuthorA).SendAsync(new SetContractTermsCommand(memo, Terms))).Error!.Type);
    }

    [Fact]
    public async Task The_card_names_only_people_and_units_one_may_name()
    {
        var id = await DraftAsync();

        Assert.Equal(ErrorType.Validation, (await SetAsync(World.AuthorA, id, Terms with { ResponsibleId = World.OutsiderA.Id })).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await SetAsync(World.AuthorA, id, Terms with { ResponsibleId = Guid.NewGuid() })).Error!.Type);
        Assert.Equal(ErrorType.Validation, (await SetAsync(World.AuthorA, id, Terms with { UnitId = World.World.SDev.Id })).Error!.Type);
        Assert.True((await SetAsync(World.AuthorA, id, Terms with { UnitId = World.World.AHr.Id })).IsSuccess);
    }

    [Fact]
    public async Task A_card_that_changed_since_it_was_shown_is_not_written_over()
    {
        var id = await DraftAsync();
        Assert.True((await SetAsync(World.AuthorA, id, Terms)).IsSuccess);

        var stale = (await Member(World.AuthorA).SendAsync(new SetContractTermsCommand(id, Terms with { Amount = 1m }))).Error!;

        Assert.Equal((ErrorType.Conflict, ContractDesk.ChangedErrorCode), (stale.Type, stale.Code));
        Assert.Equal(1000m, (await CardAsync(World.AuthorA, id)).Terms!.Amount);
    }

    [Fact]
    public async Task A_document_manager_changes_a_completed_contract_and_every_change_is_kept()
    {
        var id = await ContractAsync(Terms with { ResponsibleId = World.ReaderA.Id });

        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.ReaderA, id, Terms)).Error!.Type);
        Assert.True((await SetAsync(World.RegistrarA, id, Terms with { ResponsibleId = World.UnitViewerHr.Id, Amount = 1500m })).IsSuccess);

        var change = Assert.Single((await CardAsync(World.AuthorA, id)).Changes);
        Assert.StartsWith("Єременко", change.ChangedBy, StringComparison.Ordinal);
        Assert.Equal(
            [(ContractField.Amount, "1000.00", "1500.00"), (ContractField.Responsible, "Іваненко Ірина", "Жук Жанна")],
            change.Fields.Select(static f => (f.Field, f.Before!, f.After!)));
        var history = (await Member(World.AuthorA).SendAsync(new GetDocumentHistoryQuery(id))).Ok();
        Assert.Equal(World.RegistrarA.Id, Assert.Single(history.Events, static e => e.Type == DocumentHistoryEventType.ContractTermsChanged).Actor?.Id);
    }

    [Fact]
    public async Task The_responsible_person_opens_a_completed_contract_while_they_keep_it()
    {
        var id = await ContractAsync(Terms with { ResponsibleId = World.SignerS.Id });
        var card = await CardAsync(World.SignerS, id);
        Assert.Equal((false, false, "Нотатка"), (card.CanEdit, card.CanClose, card.Terms!.Notes!));
        Assert.True((await Member(World.SignerS).SendAsync(new GetDocumentQuery(id))).IsSuccess);

        // A participant reads the terms, not the notes.
        Assert.Null((await CardAsync(World.SignerA, id)).Terms!.Notes);

        Assert.True((await SetAsync(World.RegistrarA, id, Terms with { ResponsibleId = World.ReaderA.Id })).IsSuccess);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerS).SendAsync(new GetContractQuery(id))).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerS).SendAsync(new GetDocumentQuery(id))).Error!.Type);
    }

    [Fact]
    public async Task A_completed_supplementary_agreement_is_carried_over_once_and_never_by_itself()
    {
        var id = await ContractAsync(Terms with { ResponsibleId = World.ReaderA.Id });
        var supplement = await SupplementAsync(id);

        var author = await CardAsync(World.AuthorA, id);
        Assert.Equal(1000m, author.Terms!.Amount);
        var related = Assert.Single(author.Related);
        Assert.Equal((supplement, DocumentLinkKind.SupplementTo), (related.Id, related.Kind));
        Assert.False(author.CanEdit);
        Assert.Equal(supplement, Assert.Single(author.Supplements).Id);

        // Not without the agreement, not to hand the contract over by it, and not by just any participant.
        var changed = Terms with { ResponsibleId = World.ReaderA.Id, Amount = 3000m, Notes = null };
        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.AuthorA, id, changed)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.AuthorA, id, changed with { ResponsibleId = World.AuthorA.Id }, supplement)).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.SignerA, id, changed, supplement)).Error!.Type);
        Assert.True((await SetAsync(World.AuthorA, id, changed, supplement)).IsSuccess);

        var after = await CardAsync(World.AuthorA, id);
        Assert.Equal((3000m, "Нотатка"), (after.Terms!.Amount!.Value, after.Terms.Notes!));
        Assert.Equal(supplement, Assert.Single(after.Changes).Basis?.Id);
        Assert.Empty(after.Supplements);
        Assert.Equal(ErrorType.Forbidden, (await SetAsync(World.AuthorA, id, changed with { Amount = 4000m }, supplement)).Error!.Type);
    }

    [Fact]
    public async Task A_contract_is_closed_by_whoever_manages_documents_and_for_good()
    {
        var id = await ContractAsync();
        var shown = (await CardAsync(World.RegistrarA, id)).ChangedAt!.Value;

        Assert.Equal(ErrorType.Forbidden, (await Member(World.AuthorA).SendAsync(new TerminateContractCommand(id, Today, "Причина", shown))).Error!.Type);
        Assert.Equal(ErrorType.Conflict, (await Member(World.RegistrarA).SendAsync(new TerminateContractCommand(id, Today, "Причина", shown.AddMinutes(-1)))).Error!.Type);
        Assert.False((await Member(World.RegistrarA).SendAsync(new TerminateContractCommand(id, Today.AddDays(1), "Причина", shown))).IsSuccess);
        Assert.True((await Member(World.RegistrarA).SendAsync(new TerminateContractCommand(id, Today, "Порушення строків", shown))).IsSuccess);

        var card = await CardAsync(World.RegistrarA, id);
        Assert.Equal((ContractState.Terminated, false, false), (card.State!.Value, card.CanEdit, card.CanClose));
        Assert.Equal((ContractClosure.Terminated, "Порушення строків"), (card.Closing!.Closure, card.Closing.Reason!));
        Assert.Null((await CardAsync(World.SignerA, id)).Closing!.Reason);
        Assert.Equal(ContractDesk.ClosedErrorCode, (await SetAsync(World.RegistrarA, id, Terms with { Amount = 1m })).Error!.Code);
        Assert.Equal(ErrorType.Conflict, (await Member(World.RegistrarA).SendAsync(new CompleteContractCommand(id, Today, null, card.ChangedAt!.Value))).Error!.Type);
        Assert.Contains(AuditActions.ContractTerminated, World.Audit.Actions());
    }

    [Fact]
    public async Task Terms_being_corrected_are_shown_only_to_the_author_and_a_guest_is_shown_none()
    {
        var stage = RouteOf.Stage((World.SignerA.Id, ParticipantRole.Approve), (World.SignerB.Id, ParticipantRole.Approve));
        var id = (await Member(World.AuthorA).SendAsync(new CreateDocumentCommand("Договір", null, BuiltInDocumentTypes.Contract, World.World.AHr.Id, [stage], Cades, true, Upload()))).Ok();
        Assert.True((await GetAsync(World.SignerA, id)).IsContract);
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerB).SendAsync(new GetContractQuery(id))).Error!.Type);
        Assert.False((await Guest(World.SignerB).SendAsync(new GetDocumentQuery(id))).Ok().IsContract);

        var sent = (await GetAsync(World.SignerA, id)).SubmittedAt!.Value;
        Assert.True((await Member(World.SignerA).SendAsync(new DeclineApprovalCommand(id, sent, "Сума"))).IsSuccess);
        Pass(TimeSpan.FromMinutes(1));
        Assert.True((await SetAsync(World.AuthorA, id, Terms)).IsSuccess);

        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new GetContractQuery(id))).Error!.Type);
        Assert.False((await GetAsync(World.SignerA, id)).IsContract);
        Assert.NotNull((await CardAsync(World.AuthorA, id)).Terms);
    }
}
