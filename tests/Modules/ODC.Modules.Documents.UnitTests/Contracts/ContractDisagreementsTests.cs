using System.Text;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Commands.DeclineApproval;
using ODC.Modules.Documents.Documents.Contracts.Commands.NoteDisagreements;
using ODC.Modules.Documents.Documents.Contracts.Commands.TerminateContract;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Contracts.Persistence;
using ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;
using ODC.Modules.Documents.Documents.Contracts.Queries.GetContract;
using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Contracts;

/// <summary>
/// The disagreements on a contract: what its protocols say of them in the card, the register and the reminders, what a hidden
/// protocol tells (nothing), and who writes the note.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class ContractDisagreementsTests(PostgresDatabase database) : ContractTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The moment the first protocol of the derivation is linked.
    /// </summary>
    private static readonly DateTimeOffset Start = new(2026, 10, 1, 9, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Every state a protocol may be in, with the one before the archive.
    /// </summary>
    private static readonly (DocumentStatus Status, DocumentStatus? ArchivedFrom)[] States =
    [
        (DocumentStatus.Draft, null),
        (DocumentStatus.InSigning, null),
        (DocumentStatus.Signed, null),
        (DocumentStatus.Rejected, null),
        (DocumentStatus.Approved, null),
        (DocumentStatus.Annulled, null),
        (DocumentStatus.Archived, DocumentStatus.Signed),
        (DocumentStatus.Archived, DocumentStatus.Approved),
        (DocumentStatus.Archived, DocumentStatus.Rejected),
        (DocumentStatus.Archived, DocumentStatus.Annulled),
        (DocumentStatus.Archived, null),
    ];

    [Fact]
    public void Every_state_of_a_protocol_says_one_thing_of_the_contract()
    {
        foreach (var (status, archivedFrom) in States)
        {
            var isCompleted = IsCompleted(status, archivedFrom);
            var disagreements = Protocol(DocumentLinkKind.DisagreementsTo, status, 0, isCompleted ? 2 : null, archivedFrom);
            var settlement = Protocol(DocumentLinkKind.SettlementTo, status, 0, isCompleted ? 2 : null, archivedFrom);

            Assert.Equal(Expected(DocumentLinkKind.DisagreementsTo, status, archivedFrom), ContractDisagreements.Of([disagreements]).State);
            Assert.Equal(Expected(DocumentLinkKind.SettlementTo, status, archivedFrom), ContractDisagreements.Of([settlement]).State);
        }
    }

    [Fact]
    public void A_state_names_the_moment_it_began()
    {
        Assert.Equal((ContractDisagreementState.None, (DateTimeOffset?)null), ContractDisagreements.Of([]));
        var open = Protocol(DocumentLinkKind.DisagreementsTo, DocumentStatus.InSigning, 1, null);
        var refused = Protocol(DocumentLinkKind.DisagreementsTo, DocumentStatus.Rejected, 2, 3);
        Assert.Equal((ContractDisagreementState.Raised, Start.AddDays(1)), ContractDisagreements.Of([refused, open]));

        // The first settlement that took effect after the link settles it; the later one changes nothing.
        var settlement = Protocol(DocumentLinkKind.SettlementTo, DocumentStatus.Signed, 4, 6);
        var another = Protocol(DocumentLinkKind.SettlementTo, DocumentStatus.Signed, 4, 8);
        Assert.Equal((ContractDisagreementState.Settled, Start.AddDays(6)), ContractDisagreements.Of([another, refused, open, settlement]));

        // Its own completion settles a protocol too; the last one settled ends the disagreements.
        var agreed = Protocol(DocumentLinkKind.DisagreementsTo, DocumentStatus.Signed, 5, 7);
        Assert.Equal((ContractDisagreementState.Settled, Start.AddDays(7)), ContractDisagreements.Of([open, settlement, agreed]));

        // One completed elsewhere before it was linked counts since the link.
        var imported = Protocol(DocumentLinkKind.SettlementTo, DocumentStatus.Signed, 9, 2);
        Assert.Equal((ContractDisagreementState.Settled, Start.AddDays(9)), ContractDisagreements.Of([open, imported]));
    }

    [Fact]
    public void Disagreements_raised_after_a_settlement_are_new_ones()
    {
        var first = Protocol(DocumentLinkKind.DisagreementsTo, DocumentStatus.Rejected, 0, 1);
        var settlement = Protocol(DocumentLinkKind.SettlementTo, DocumentStatus.Signed, 2, 3);
        var second = Protocol(DocumentLinkKind.DisagreementsTo, DocumentStatus.InSigning, 5, null);

        Assert.Equal((ContractDisagreementState.Raised, Start.AddDays(5)), ContractDisagreements.Of([first, settlement, second]));
    }

    [Fact]
    public async Task The_filter_agrees_with_the_card_whatever_the_state_of_the_protocol()
    {
        var expected = new Dictionary<Guid, ContractDisagreementState> { [await CardedDraftAsync()] = ContractDisagreementState.None };
        foreach (var kind in new[] { DocumentLinkKind.DisagreementsTo, DocumentLinkKind.SettlementTo })
        {
            foreach (var (status, archivedFrom) in States)
            {
                var contract = await CardedDraftAsync();
                await ForceAsync(await ProtocolAsync(contract, kind), status, archivedFrom);
                expected[contract] = Expected(kind, status, archivedFrom);
            }
        }

        // An open protocol with a completed settlement linked after it, and with one completed before it.
        var settled = await CardedDraftAsync();
        await ProtocolAsync(settled, DocumentLinkKind.DisagreementsTo);
        Pass(TimeSpan.FromHours(1));
        await ForceAsync(await ProtocolAsync(settled, DocumentLinkKind.SettlementTo), DocumentStatus.Approved, null);
        expected[settled] = ContractDisagreementState.Settled;
        var raised = await CardedDraftAsync();
        await ForceAsync(await ProtocolAsync(raised, DocumentLinkKind.SettlementTo), DocumentStatus.Approved, null);
        Pass(TimeSpan.FromHours(1));
        await ProtocolAsync(raised, DocumentLinkKind.DisagreementsTo);
        expected[raised] = ContractDisagreementState.Raised;

        foreach (var state in Enum.GetValues<ContractDisagreementState>())
        {
            var found = (await Member(World.AuthorA).SendAsync(new ListContractsQuery { Disagreements = state, PageSize = 100 })).Ok().Items;
            Assert.Equal(expected.Where(e => e.Value == state).Select(static e => e.Key).Order(), found.Select(static c => c.DocumentId).Order());
            Assert.All(found, c => Assert.Equal(state, c.Disagreements));
        }

        foreach (var (contract, state) in expected)
        {
            Assert.Equal(state, (await CardAsync(World.AuthorA, contract)).Disagreements.State);
        }
    }

    [Fact]
    public async Task A_protocol_its_parties_completed_settles_the_contract_by_itself()
    {
        var contract = await ContractAsync();
        var linkedAt = World.Clock.Now;
        var protocol = await ProtocolAsync(contract, DocumentLinkKind.DisagreementsTo);

        var raised = (await CardAsync(World.AuthorA, contract)).Disagreements;
        Assert.Equal((ContractDisagreementState.Raised, linkedAt, true), (raised.State, raised.Since, raised.CanAddProtocol));
        Assert.Equal((protocol, DocumentStatus.Draft, (DateTimeOffset?)null), (Assert.Single(raised.Protocols).Id, raised.Protocols[0].Status, raised.Protocols[0].CompletedAt));

        Pass(TimeSpan.FromHours(1));
        var completedAt = World.Clock.Now;
        await CompleteAsync(protocol);

        var settled = (await CardAsync(World.AuthorA, contract)).Disagreements;
        Assert.Equal((ContractDisagreementState.Settled, completedAt, completedAt), (settled.State, settled.Since, settled.Protocols[0].CompletedAt));
        Assert.Empty((await CardAsync(World.AuthorA, contract)).Related);
    }

    [Fact]
    public async Task A_refused_protocol_stays_unsettled_until_a_settlement_is_completed()
    {
        var contract = await ContractAsync();
        var protocol = await ProtocolAsync(contract, DocumentLinkKind.DisagreementsTo);
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(protocol, DocumentStatus.InSigning))).IsSuccess);
        var sent = (await GetAsync(World.SignerA, protocol)).SubmittedAt!.Value;
        Assert.True((await Member(World.SignerA).SendAsync(new DeclineApprovalCommand(protocol, sent, "Не погоджуємося"))).IsSuccess);
        Assert.Equal(ContractDisagreementState.Raised, (await CardAsync(World.AuthorA, contract)).Disagreements.State);

        Pass(TimeSpan.FromHours(1));
        var settlement = await ProtocolAsync(contract, DocumentLinkKind.SettlementTo);
        Assert.Equal(ContractDisagreementState.Raised, (await CardAsync(World.AuthorA, contract)).Disagreements.State);
        await CompleteAsync(settlement);

        var card = (await CardAsync(World.AuthorA, contract)).Disagreements;
        Assert.Equal(ContractDisagreementState.Settled, card.State);
        Assert.Equal([settlement, protocol], card.Protocols.Select(static p => p.Id));
        Assert.Null(card.Protocols[1].CompletedAt);
    }

    [Fact]
    public async Task A_protocol_the_reader_does_not_see_is_neither_listed_nor_counted()
    {
        var contract = await ContractAsync(Terms with { ResponsibleId = World.SignerS.Id });
        var protocol = await ProtocolAsync(contract, DocumentLinkKind.DisagreementsTo);

        // The person responsible sees the contract alone; its participant gets the protocol only when it is sent.
        await AssertHiddenAsync(World.SignerS, contract);
        await AssertHiddenAsync(World.SignerA, contract);

        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(protocol, DocumentStatus.InSigning))).IsSuccess);
        await AssertHiddenAsync(World.SignerS, contract);
        Assert.Equal(protocol, Assert.Single((await CardAsync(World.SignerA, contract)).Disagreements.Protocols).Id);
        Assert.Equal([contract], await FindAsync(World.SignerA, ContractDisagreementState.Raised));
    }

    [Fact]
    public async Task The_export_has_the_state_and_audits_the_filter()
    {
        await ContractAsync(Terms with { Subject = "Спірний предмет" });
        await ProtocolAsync((await FindAsync(World.AuthorA, ContractDisagreementState.None))[0], DocumentLinkKind.DisagreementsTo);
        await ContractAsync(Terms with { Subject = "Узгоджений предмет" });

        var query = new ExportContractsQuery(new ListContractsQuery { Disagreements = ContractDisagreementState.Raised }, RegisterFormat.Csv);
        var file = (await Member(World.AuthorA).SendAsync(query)).Ok();

        using var reader = new StreamReader(file.Content, Encoding.UTF8);
        var text = await reader.ReadToEndAsync(Token);
        Assert.Contains("Спірний предмет", text, StringComparison.Ordinal);
        Assert.Contains("Не врегульовано", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Узгоджений предмет", text, StringComparison.Ordinal);
        var entry = Assert.Single(World.Audit.Entries, static e => e.Action == AuditActions.ContractsExported);
        Assert.Contains("розбіжності", entry.Details!, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_note_is_written_by_whoever_keeps_the_contract_and_read_by_them_alone()
    {
        var contract = await ContractAsync(Terms with { ResponsibleId = World.SignerS.Id });
        Assert.True((await CardAsync(World.SignerS, contract)).Disagreements.CanNote);
        Assert.False((await CardAsync(World.AuthorA, contract)).Disagreements.CanNote);
        Assert.False((await CardAsync(World.SignerA, contract)).Disagreements.CanNote);

        Assert.True((await NoteAsync(World.SignerS, contract, "  Чекаємо на відповідь  ")).IsSuccess);
        Pass(TimeSpan.FromMinutes(1));
        Assert.True((await NoteAsync(World.RegistrarA, contract, "Зустріч у четвер")).IsSuccess);
        Assert.Equal(ErrorType.Forbidden, (await NoteAsync(World.AuthorA, contract, "Ні")).Error!.Type);
        Assert.Equal(ErrorType.Forbidden, (await NoteAsync(World.SignerA, contract, "Ні")).Error!.Type);

        var card = await CardAsync(World.SignerS, contract);
        Assert.Equal("Зустріч у четвер", card.Disagreements.Note);
        Assert.Null((await CardAsync(World.SignerA, contract)).Disagreements.Note);

        // The history of the terms says that it changed, never what it says.
        Assert.Equal(2, card.Changes.Count);
        Assert.All(card.Changes, static c => Assert.Equal((ContractField.DisagreementNote, (string?)null, (string?)null), (Assert.Single(c.Fields).Field, c.Fields[0].Before, c.Fields[0].After)));
        Assert.Equal(2, World.Audit.Actions().Count(static a => a == AuditActions.ContractDisagreementNoteChanged));

        // The same note again changes nothing.
        Assert.True((await NoteAsync(World.RegistrarA, contract, "Зустріч у четвер")).IsSuccess);
        Assert.Equal(card.ChangedAt, (await CardAsync(World.SignerS, contract)).ChangedAt);
    }

    [Fact]
    public async Task The_author_writes_the_note_while_the_contract_is_on_its_route()
    {
        var contract = await CardedDraftAsync();
        Assert.True((await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(contract, DocumentStatus.InSigning))).IsSuccess);

        Assert.True((await NoteAsync(World.AuthorA, contract, "Пункт 4.2")).IsSuccess);

        var card = await CardAsync(World.AuthorA, contract);
        Assert.Equal(("Пункт 4.2", 0), (card.Disagreements.Note, card.Changes.Count));
    }

    [Fact]
    public async Task A_note_is_refused_over_another_change_and_in_a_closed_contract()
    {
        var contract = await ContractAsync();
        var shown = (await CardAsync(World.RegistrarA, contract)).ChangedAt!.Value;
        Pass(TimeSpan.FromMinutes(1));
        Assert.True((await NoteAsync(World.RegistrarA, contract, "Перша")).IsSuccess);

        var stale = await Member(World.RegistrarA).SendAsync(new NoteDisagreementsCommand(contract, "Друга", shown));
        Assert.Equal((ErrorType.Conflict, ContractDesk.ChangedErrorCode), (stale.Error!.Type, stale.Error.Code));

        // Unsettled disagreements do not keep a contract from being closed.
        await ProtocolAsync(contract, DocumentLinkKind.DisagreementsTo);
        shown = (await CardAsync(World.RegistrarA, contract)).ChangedAt!.Value;
        Assert.True((await Member(World.RegistrarA).SendAsync(new TerminateContractCommand(contract, new DateOnly(2026, 10, 21), "Причина", shown))).IsSuccess);
        Assert.Equal(ContractDesk.ClosedErrorCode, (await NoteAsync(World.RegistrarA, contract, "Третя")).Error!.Code);
        var card = (await CardAsync(World.AuthorA, contract)).Disagreements;
        Assert.Equal((ContractDisagreementState.Raised, false, false), (card.State, card.CanNote, card.CanAddProtocol));
    }

    [Fact]
    public async Task Whoever_is_not_shown_the_card_neither_reads_nor_writes_of_the_disagreements()
    {
        var contract = await ContractAsync();
        var memo = await DraftAsync("Записка", BuiltInDocumentTypes.Memo);

        Assert.False((await Guest(World.SignerA).SendAsync(new GetContractQuery(contract))).IsSuccess);
        Assert.Equal(ErrorType.NotFound, (await Guest(World.SignerA).SendAsync(new NoteDisagreementsCommand(contract, "Ні", World.Clock.Now))).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerS).SendAsync(new NoteDisagreementsCommand(contract, "Ні", World.Clock.Now))).Error!.Type);
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new NoteDisagreementsCommand(memo, "Ні", World.Clock.Now))).Error!.Type);
    }

    [Fact]
    public async Task A_reminder_mentions_the_disagreements_only_to_whoever_sees_their_protocol()
    {
        var end = new DateOnly(2026, 11, 10);
        var contract = await ContractAsync(Terms with { EndsOn = end, ResponsibleId = World.SignerS.Id });
        var protocol = await ProtocolAsync(contract, DocumentLinkKind.DisagreementsTo);

        await RemindAsync(contract, end);
        Assert.Equal("2026-11-10+disagreements", await CodeAsync(World.AuthorA, contract));
        Assert.Equal("2026-11-10", await CodeAsync(World.SignerS, contract));

        // Settled meanwhile: the reminder that repeats the unread one takes its mention back.
        await CompleteAsync(protocol);
        await RemindAsync(contract, end);
        Assert.Equal("2026-11-10", await CodeAsync(World.AuthorA, contract));
    }

    /// <summary>
    /// What one protocol alone says of its contract.
    /// </summary>
    /// <param name="kind">What it is to the contract.</param>
    /// <param name="status">Its state.</param>
    /// <param name="archivedFrom">The state before the archive.</param>
    /// <returns>The state of the disagreements.</returns>
    private static ContractDisagreementState Expected(DocumentLinkKind kind, DocumentStatus status, DocumentStatus? archivedFrom)
    {
        if (IsCompleted(status, archivedFrom))
        {
            return ContractDisagreementState.Settled;
        }

        var isOpen = status is DocumentStatus.Draft or DocumentStatus.InSigning or DocumentStatus.Rejected;
        return isOpen && kind == DocumentLinkKind.DisagreementsTo ? ContractDisagreementState.Raised : ContractDisagreementState.None;
    }

    /// <summary>
    /// Whether the parties completed a document of a state.
    /// </summary>
    /// <param name="status">The state.</param>
    /// <param name="archivedFrom">The state before the archive.</param>
    /// <returns>Whether they did.</returns>
    private static bool IsCompleted(DocumentStatus status, DocumentStatus? archivedFrom)
        => status is DocumentStatus.Signed or DocumentStatus.Approved || archivedFrom is DocumentStatus.Signed or DocumentStatus.Approved;

    /// <summary>
    /// A protocol for the derivation in memory.
    /// </summary>
    /// <param name="kind">What it is to the contract.</param>
    /// <param name="status">Its state.</param>
    /// <param name="linkedOn">The day it was linked, counted from the start.</param>
    /// <param name="endedOn">The day its route ended.</param>
    /// <param name="archivedFrom">The state before the archive.</param>
    /// <returns>The protocol.</returns>
    private static ContractProtocol Protocol(DocumentLinkKind kind, DocumentStatus status, int linkedOn, int? endedOn, DocumentStatus? archivedFrom = null)
        => new(Guid.Empty, Guid.NewGuid(), null, "Протокол", kind, Start.AddDays(linkedOn), status, archivedFrom, endedOn is { } day ? Start.AddDays(day) : null);

    /// <summary>
    /// Registers a draft contract with its terms.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> CardedDraftAsync()
    {
        var id = await DraftAsync();
        Assert.True((await SetAsync(World.AuthorA, id, Terms)).IsSuccess);
        return id;
    }

    /// <summary>
    /// Registers a draft of author A linked to a contract as a protocol.
    /// </summary>
    /// <param name="contractId">The contract.</param>
    /// <param name="kind">What the draft is to it.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> ProtocolAsync(Guid contractId, DocumentLinkKind kind)
    {
        var id = await DraftAsync("Протокол", BuiltInDocumentTypes.Memo);
        (await Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(id, contractId, kind))).Ok();
        return id;
    }

    /// <summary>
    /// Writes the state of a document into the database, past the rules of its route.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="status">The state.</param>
    /// <param name="archivedFrom">The state before the archive.</param>
    /// <returns>A task.</returns>
    private async Task ForceAsync(Guid id, DocumentStatus status, DocumentStatus? archivedFrom)
    {
        DateTimeOffset? completedAt = IsCompleted(status, archivedFrom) || status == DocumentStatus.Rejected ? World.Clock.Now : null;
        DateTimeOffset? annulledAt = status == DocumentStatus.Annulled || archivedFrom == DocumentStatus.Annulled ? World.Clock.Now : null;
        await using var db = World.OpenContext();
        var changed = await db.Documents.Where(d => d.Id == id).ExecuteUpdateAsync(
            s => s
                .SetProperty(static d => d.Status, status)
                .SetProperty(static d => d.ArchivedFrom, archivedFrom)
                .SetProperty(static d => d.CompletedAt, completedAt)
                .SetProperty(static d => d.AnnulledAt, annulledAt),
            Token);
        Assert.Equal(1, changed);
    }

    /// <summary>
    /// Checks that a reader of a contract is told of no disagreements.
    /// </summary>
    /// <param name="user">The reader.</param>
    /// <param name="contract">The contract.</param>
    /// <returns>A task.</returns>
    private async Task AssertHiddenAsync(User user, Guid contract)
    {
        var card = (await CardAsync(user, contract)).Disagreements;
        Assert.Equal((ContractDisagreementState.None, (DateTimeOffset?)null, 0), (card.State, card.Since, card.Protocols.Count));
        Assert.Empty(await FindAsync(user, ContractDisagreementState.Raised));
        Assert.Equal([contract], await FindAsync(user, ContractDisagreementState.None));
    }

    /// <summary>
    /// The contracts of a state.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="state">The state.</param>
    /// <returns>The identifiers.</returns>
    private async Task<List<Guid>> FindAsync(User user, ContractDisagreementState state)
        => [.. (await Member(user).SendAsync(new ListContractsQuery { Disagreements = state })).Ok().Items.Select(static c => c.DocumentId)];

    /// <summary>
    /// Writes the note over the card as it is now.
    /// </summary>
    /// <param name="user">Who writes.</param>
    /// <param name="contract">The contract.</param>
    /// <param name="note">The note.</param>
    /// <returns>The answer.</returns>
    private async Task<Result> NoteAsync(User user, Guid contract, string note)
    {
        var shown = (await CardAsync(World.AuthorA, contract)).ChangedAt!.Value;
        return await Member(user).SendAsync(new NoteDisagreementsCommand(contract, note, shown));
    }

    /// <summary>
    /// Delivers the reminder of the end of a contract.
    /// </summary>
    /// <param name="contract">The contract.</param>
    /// <param name="end">Its last day.</param>
    /// <returns>A task.</returns>
    private async Task RemindAsync(Guid contract, DateOnly end)
    {
        var reaction = Member(World.RegistrarA).Get<IEnumerable<IDomainEventHandler<ContractReminderDue>>>().OfType<ContractNotifications>().Single();
        await reaction.HandleAsync(new ContractReminderDue(contract, end, ContractReminder.Expiring), Token);
    }

    /// <summary>
    /// The code of the one reminder of a contract a person has.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="contract">The contract.</param>
    /// <returns>The code.</returns>
    private async Task<string?> CodeAsync(User user, Guid contract)
    {
        await using var db = World.OpenContext();
        return (await db.Set<Notification>().AsNoTracking().SingleAsync(n => n.UserId == user.Id && n.EntityId == contract && n.Kind == NotificationKind.ContractExpiring, Token)).Code;
    }
}
