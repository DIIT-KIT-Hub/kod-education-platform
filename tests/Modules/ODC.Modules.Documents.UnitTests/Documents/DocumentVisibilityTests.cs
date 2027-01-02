using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Acquaintance.Commands.StartAcquaintance;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Appeals.Commands.LinkAppealFile;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Documents.Commands.ApproveDocument;
using ODC.Modules.Documents.Documents.Commands.ChangeDocumentStatus;
using ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;
using ODC.Modules.Documents.Documents.Contracts.Domain;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Packages.Commands.AddAnnex;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Services;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Documents.Resolutions.Commands.CreateResolution;
using ODC.Modules.Documents.Resolutions.Domain;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Modules.Documents.Substitution.Domain;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Domain.Access;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The one rule of who sees which document, over a cabinet where every ground of it stands at once: nobody sees a document
/// more or less than their ground opens, the set and the check of a few documents say the same, and the grounds reach the
/// database as a union of sets.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed partial class DocumentVisibilityTests(PostgresDatabase database) : AppealTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The sets every member's rule is made of beside the units: their own documents, the routes, the substitution, and two
    /// each of the acquaintance, the resolutions, the contracts and the appeals, and four of the deal rooms (what was sent,
    /// and the drafts a room shows).
    /// </summary>
    private const int Grounds = 15;

    /// <summary>
    /// The documents of the cabinet by the names the expectations use.
    /// </summary>
    private readonly Dictionary<string, Guid> _documents = [];

    [Fact]
    public async Task Everybody_sees_exactly_what_their_ground_opens()
    {
        var substitute = Employee("substitute", "Рудник");
        var acquainted = Employee("acquainted", "Савченко");
        var assigned = Employee("assigned", "Ткаченко");
        var responsible = Employee("responsible", "Усенко");
        var executor = Employee("executor", "Франко");
        var dealing = Employee("dealing", "Цимбал");
        var head = Head();

        // The packages of author A, each opened to somebody on a ground of its own.
        await DraftAsync("draft", BuiltInDocumentTypes.Order, World.SignerA);
        await CompleteAsync("order", World.SignerA);
        await CompleteAsync("task", World.SignerA);
        await DraftAsync("contract", BuiltInDocumentTypes.Contract, World.SignerA);
        var terms = new ContractTermValues(
            "12-К", new DateOnly(2026, 1, 1), "Постачання паперу", 1000m, "UAH", true, new DateOnly(2026, 1, 1), new DateOnly(2027, 3, 31), ContractProlongation.None, null, null, responsible.Id, null, null);
        Done(await Member(World.AuthorA).SendAsync(new SetContractTermsCommand(_documents["contract"], terms)));

        // A draft that names the responsible person opens nothing to them yet.
        Assert.Empty(await SeenAsync(Member(responsible)));
        await SendAsync("contract");
        await ApproveAsync("contract", World.SignerA);
        await CompleteAsync("archived", World.SignerA2);
        Done(await Member(World.AuthorA).SendAsync(new ChangeDocumentStatusCommand(_documents["archived"], DocumentStatus.Archived)));

        // Signer A2 leaves and is put on another route afterwards.
        await World.Db.Members.Where(m => m.Id == World.SignerA2.Id).ExecuteUpdateAsync(s => s.SetProperty(static m => m.LeftAt, World.Clock.Now), Token);
        Pass(TimeSpan.FromMinutes(1));
        await DraftAsync("after", BuiltInDocumentTypes.Order, World.SignerA2);
        await SendAsync("after");

        // Signer A is away while a document waits for them; a person of organization B is on its next stage.
        await DraftAsync("waiting", BuiltInDocumentTypes.Order, World.SignerA, World.SignerB);
        await SendAsync("waiting");
        Dated.Set<MemberAbsence>().Add(new MemberAbsence(World.SignerA.Id, substitute.Id, Today, Today.AddDays(3), null, World.SignerA.Id, World.Clock.Now));
        await Dated.SaveChangesAsync(Token);

        (await Member(World.AuthorA).SendAsync(new StartAcquaintanceCommand(_documents["order"], [new RecipientChoice(AcquaintanceSourceKind.Person, acquainted.Id, null, false)], null, null, false))).Ok();
        (await Member(head).SendAsync(new CreateResolutionCommand(_documents["task"], new ResolutionDraft("Підготувати відповідь", null, false, [new ResolutionPerson(assigned.Id, ResolutionPart.Responsible)])))).Ok();

        // A received letter with an annex belongs to an appeal; another one to none.
        _documents["letter"] = await ReceiveAsync("15");
        _documents["letter/1"] = await ReceiveAsync("16");
        _documents["other letter"] = await ReceiveAsync("17");
        var appeal = await TakeAsync(Manager, Received(World.World.A, executor));
        Done(await Member(Manager).SendAsync(new LinkAppealFileCommand(appeal, _documents["letter"], await AppealRevisionAsync(appeal))));
        await World.Db.Documents.Where(d => d.Id == _documents["letter/1"]).ExecuteUpdateAsync(
            s => s.SetProperty(static d => d.PackageId, _documents["letter"]).SetProperty(static d => d.PackageOrder, 1),
            Token);

        // Two deal rooms, the second in the archive, which guests open no more; a draft opens only where its room shows it.
        await DraftAsync("hidden draft", BuiltInDocumentTypes.Order, World.SignerA);
        await RoomAsync(DealRoomState.Open, [dealing, World.AuditorB], ["task", "hidden draft"], ["draft"]);
        await RoomAsync(DealRoomState.Archived, [dealing, World.SignerB], ["order"], []);

        string[] all = [.. _documents.Keys];
        string[] authored = [.. all.Where(static name => !name.Contains("letter", StringComparison.Ordinal))];
        await SeesAsync(Member(World.AuthorA), authored);
        await SeesAsync(Member(World.SignerA), "order", "order/1", "task", "task/1", "contract", "contract/1", "waiting", "waiting/1");
        await SeesAsync(Member(substitute), "waiting", "waiting/1");
        await SeesAsync(Member(acquainted), "order", "order/1");
        await SeesAsync(Member(assigned), "task", "task/1");
        await SeesAsync(Member(responsible), "contract", "contract/1");
        await SeesAsync(Member(executor), "letter", "letter/1");
        await SeesAsync(Member(dealing), "task", "task/1", "draft", "draft/1", "order", "order/1");
        await SeesAsync(Member(World.ReaderA));

        // By a unit and by the organization; the subsidiary holds none of these documents.
        await SeesAsync(Member(World.UnitViewerHr), all);
        await SeesAsync(Member(World.RegistrarA), all);
        await SeesAsync(Member(World.AuditorB), all);
        await SeesAsync(Member(World.SignerS));

        // Guests: only what they were admitted to, and of a former member only since they left.
        await SeesAsync(Guest(World.SignerB), "waiting", "waiting/1");
        await SeesAsync(Guest(World.SignerA2), "after", "after/1");
        await SeesAsync(Guest(World.AuditorB), "task", "task/1", "draft", "draft/1");
        await SeesAsync(Guest(World.AuthorA));
        await SeesAsync(Guest(acquainted));

        // What the substitute decided stays theirs, with the annex, after the absence.
        await ApproveAsync("waiting", substitute);
        await Dated.Set<MemberAbsence>().ExecuteDeleteAsync(Token);
        await SeesAsync(Member(substitute), "waiting", "waiting/1");
    }

    [Fact]
    public async Task The_register_reads_the_grounds_as_a_union_in_its_count_and_its_page()
    {
        await DraftAsync("sent", BuiltInDocumentTypes.Order, World.SignerA);
        await SendAsync("sent");
        var sql = new SqlRecorder();
        await using var db = World.OpenContext(sql);

        var page = (await World.As(World.SignerA, db).SendAsync(new ListDocumentsQuery())).Ok();

        Assert.Equal(_documents["sent"], Assert.Single(page.Items).Id);
        var reads = sql.Commands.Where(static c => c.Contains("UNION", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, reads.Count);
        Assert.All(reads, static c => Assert.True(Unions().Count(c) >= Grounds - 1, c));
        Assert.All(reads, static c => Assert.DoesNotMatch(AlternativeSets(), c));
    }

    [Fact]
    public async Task The_check_of_one_document_is_one_statement_that_asks_every_ground_about_it_alone()
    {
        await DraftAsync("sent", BuiltInDocumentTypes.Order, World.SignerA);
        await SendAsync("sent");
        var sql = new SqlRecorder();
        await using var db = World.OpenContext(sql);

        Assert.True(await World.As(World.SignerA, db).Get<DocumentService>().IsVisibleAsync(_documents["sent"], Token));

        var check = Assert.Single(sql.Commands, static c => c.Contains("UNION", StringComparison.Ordinal));
        Assert.StartsWith("SELECT EXISTS", check, StringComparison.Ordinal);
        Assert.DoesNotMatch(AlternativeSets(), check);

        // The document itself and each of the grounds are narrowed to it.
        Assert.True(Narrowings().Count(check) > Grounds, check);
    }

    /// <summary>
    /// The unions of a statement.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\bUNION\b", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Unions();

    /// <summary>
    /// The conditions that name the documents asked about.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"= ANY \(@among", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Narrowings();

    /// <summary>
    /// Sets of identifiers joined by "or" instead of a union: PostgreSQL reads the whole table for them.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\bOR \w+\.(id|package_id) IN \(\s*SELECT", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AlternativeSets();

    /// <summary>
    /// Fails unless a change was made.
    /// </summary>
    /// <param name="result">The answer.</param>
    private static void Done(Result result) => Assert.True(result.IsSuccess, result.Error?.Message);

    /// <summary>
    /// Adds an employee of the HR division who sees only what a ground of theirs opens.
    /// </summary>
    /// <param name="mailbox">The mailbox.</param>
    /// <param name="lastName">The last name.</param>
    /// <returns>The person.</returns>
    private User Employee(string mailbox, string lastName) => World.Person($"{mailbox}@example.com", lastName, "Яна", World.World.AHr, World.Reader);

    /// <summary>
    /// Adds the head of organization A, who writes resolutions.
    /// </summary>
    /// <returns>The person.</returns>
    private User Head()
    {
        var role = new Role("head", "Керівник", null, isSystem: false);
        role.SetPermissions([Permissions.Documents.View, Permissions.Documents.ViewOrganization, Permissions.Documents.Resolve]);
        World.World.Master.Roles.Add(role);
        World.World.Master.SaveChanges();
        return World.Person("head.a@example.com", "Харченко", "Яна", World.World.A, role);
    }

    /// <summary>
    /// Writes down a deal room with its people and documents.
    /// </summary>
    /// <param name="state">The state of the room.</param>
    /// <param name="members">Its members.</param>
    /// <param name="documents">Its documents.</param>
    /// <param name="drafts">Those of its documents whose drafts it shows.</param>
    /// <returns>A task.</returns>
    private async Task RoomAsync(DealRoomState state, User[] members, string[] documents, string[] drafts)
    {
        var now = World.Clock.Now;
        var room = new DealRoom("Угода", null, World.World.A.Id, World.AuthorA.Id);
        World.Db.Add(room);
        World.Db.AddRange(members.Select(m => new DealRoomMember(room.Id, m.Id, DealRoomRole.Member, World.AuthorA.Id, now)));
        foreach (var name in documents.Concat(drafts))
        {
            var held = new DealRoomDocument(room.Id, _documents[name], World.AuthorA.Id, 1, now);
            held.ShowDraft(drafts.Contains(name));
            World.Db.Add(held);
        }

        await World.Db.SaveChangesAsync(Token);
        await World.Db.Set<DealRoom>().Where(r => r.Id == room.Id).ExecuteUpdateAsync(s => s.SetProperty(static r => r.State, state).SetProperty(static r => r.ClosedAt, state == DealRoomState.Open ? null : now), Token);
    }

    /// <summary>
    /// Registers a draft of author A with one annex; its people approve it one after another.
    /// </summary>
    /// <param name="name">The name of the document; its annex is "name/1".</param>
    /// <param name="typeId">The type.</param>
    /// <param name="people">The route.</param>
    /// <returns>A task.</returns>
    private async Task DraftAsync(string name, Guid typeId, params User[] people)
    {
        var stages = people.Select(static p => RouteOf.Stage((p.Id, ParticipantRole.Approve))).ToList();
        var main = (await Member(World.AuthorA).SendAsync(Create([], title: name) with { Stages = stages, DocumentTypeId = typeId })).Ok();
        _documents[name] = main;
        _documents[$"{name}/1"] = (await Member(World.AuthorA).SendAsync(new AddAnnexCommand(main, Upload("annex.pdf", $"%PDF-1.4 {name}")))).Ok();
    }

    /// <summary>
    /// Sends a draft with its annex.
    /// </summary>
    /// <param name="name">The document.</param>
    /// <returns>A task.</returns>
    private async Task SendAsync(string name) => Done(await Member(World.AuthorA).SendAsync(await SendingAsync(_documents[name])));

    /// <summary>
    /// Approves a document with its annex.
    /// </summary>
    /// <param name="name">The document.</param>
    /// <param name="user">Who approves.</param>
    /// <returns>A task.</returns>
    private async Task ApproveAsync(string name, User user)
    {
        var sent = (await Member(user).SendAsync(new GetDocumentQuery(_documents[name]))).Ok().SubmittedAt!.Value;
        Done(await Member(user).SendAsync(new ApproveDocumentCommand(_documents[name], sent, null)));
    }

    /// <summary>
    /// Registers an order of author A with an annex and has it approved.
    /// </summary>
    /// <param name="name">The document.</param>
    /// <param name="approver">Who approves it.</param>
    /// <returns>A task.</returns>
    private async Task CompleteAsync(string name, User approver)
    {
        await DraftAsync(name, BuiltInDocumentTypes.Order, approver);
        await SendAsync(name);
        await ApproveAsync(name, approver);
    }

    /// <summary>
    /// The names of the documents a person sees, by the set of everything visible.
    /// </summary>
    /// <param name="session">The person.</param>
    /// <returns>The names in their order.</returns>
    private async Task<List<string>> SeenAsync(DocumentWorld.Session session)
    {
        var all = session.Get<OrganizationDbContext>().Documents.AsNoTracking();
        return await NamesAsync(await session.Get<DocumentVisibility>().FilterVisibleAsync(all, Token));
    }

    /// <summary>
    /// Holds what a person sees to the names given, by the set, by the check of named documents and by the annexes of each.
    /// </summary>
    /// <param name="session">The person.</param>
    /// <param name="expected">The names.</param>
    /// <returns>A task.</returns>
    private async Task SeesAsync(DocumentWorld.Session session, params string[] expected)
    {
        var names = expected.Order(StringComparer.Ordinal).ToList();
        var visibility = session.Get<DocumentVisibility>();

        Assert.Equal(names, await SeenAsync(session));
        Assert.Equal(names, await NamesAsync(await visibility.FindAmongAsync(_documents.Values, Token)));
        foreach (var (name, id) in _documents)
        {
            Assert.Equal(names.Contains(name), await (await visibility.FindAmongAsync([id], Token)).AnyAsync(Token));
            Assert.Equal(names.FindAll(n => n == $"{name}/1"), await NamesAsync(await visibility.FindAnnexesAsync(id, Token)));
        }
    }

    /// <summary>
    /// Reads the documents of a query by their names; one read twice shows twice.
    /// </summary>
    /// <param name="query">The query.</param>
    /// <returns>The names in their order.</returns>
    private async Task<List<string>> NamesAsync(IQueryable<Document> query)
    {
        var names = _documents.ToDictionary(static d => d.Value, static d => d.Key);
        var ids = await query.Select(static d => d.Id).ToListAsync(Token);
        return [.. ids.Select(id => names[id]).Order(StringComparer.Ordinal)];
    }
}
