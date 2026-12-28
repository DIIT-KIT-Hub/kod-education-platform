using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.Documents.Links.Commands.AddDocumentLink;
using ODC.Modules.Documents.Documents.Links.Commands.RemoveDocumentLink;
using ODC.Modules.Documents.Documents.Links.Domain;
using ODC.Modules.Documents.Documents.Links.Dtos;
using ODC.Modules.Documents.Documents.Links.Queries.ListDocumentLinks;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The links between documents: shown on both cards, only to whoever sees the other document, and changed by the author of
/// the document they are made from.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentLinkTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task A_link_is_on_both_cards_and_reads_the_other_way_round_on_the_second()
    {
        var old = await RegisterAsync();
        var draft = await RegisterAsync(submit: false);
        var link = (await LinkAsync(draft, old, DocumentLinkKind.Replaces)).Ok();

        var from = await LinksAsync(World.AuthorA, draft);
        var to = await LinksAsync(World.AuthorA, old);
        Assert.True(from.CanEdit);
        Assert.False(to.CanEdit);
        Assert.Equal((link, DocumentLinkKind.Replaces, false, old), Told(Assert.Single(from.Items)));
        Assert.Equal((link, DocumentLinkKind.Replaces, true, draft), Told(Assert.Single(to.Items)));

        Assert.True((await Member(World.AuthorA).SendAsync(new RemoveDocumentLinkCommand(draft, link))).IsSuccess);
        Assert.Empty((await LinksAsync(World.AuthorA, old)).Items);
        Assert.Equal([AuditActions.DocumentLinked, AuditActions.DocumentUnlinked], World.Audit.Actions().Where(static a => a is AuditActions.DocumentLinked or AuditActions.DocumentUnlinked));
    }

    [Fact]
    public async Task A_linked_document_the_reader_does_not_see_is_not_there()
    {
        var hidden = await RegisterAsync(submit: true, World.SignerA2);
        var draft = await RegisterAsync(submit: false, World.SignerA);
        (await LinkAsync(draft, hidden)).Ok();
        Assert.True((await Member(World.AuthorA).SendAsync(await SendingAsync(draft))).IsSuccess);

        Assert.Empty((await LinksAsync(World.SignerA, draft)).Items);
        Assert.Empty((await LinksAsync(World.SignerA2, hidden)).Items);
        Assert.Single((await LinksAsync(World.AuthorA, draft)).Items);
        Assert.Equal(ErrorType.NotFound, (await Member(World.SignerA).SendAsync(new ListDocumentLinksQuery(hidden))).Failure());
    }

    [Fact]
    public async Task A_link_added_while_a_document_is_corrected_waits_for_its_next_sending()
    {
        var other = await RegisterAsync(submit: true, World.SignerA);
        var id = await RegisterAsync(submit: true, World.SignerA);
        await RefuseAsync(id, World.SignerA);
        Pass(TimeSpan.FromMinutes(1));
        (await LinkAsync(id, other)).Ok();

        Assert.Empty((await LinksAsync(World.SignerA, id)).Items);
        Assert.Empty((await LinksAsync(World.SignerA, other)).Items);
        Pass(TimeSpan.FromMinutes(1));
        await CorrectAsync(id, "Виправлений", submit: true, World.SignerA);
        Assert.Single((await LinksAsync(World.SignerA, id)).Items);
        Assert.Single((await LinksAsync(World.SignerA, other)).Items);
    }

    [Fact]
    public async Task A_document_is_linked_once_in_a_way_and_never_to_itself()
    {
        var other = await RegisterAsync(submit: false);
        var id = await RegisterAsync(submit: false);
        (await LinkAsync(id, other, DocumentLinkKind.AnnexTo)).Ok();
        (await LinkAsync(id, other)).Ok();

        Assert.Equal(AddDocumentLinkHandler.ExistsErrorCode, (await LinkAsync(id, other, DocumentLinkKind.AnnexTo)).Error?.Code);
        Assert.Equal(AddDocumentLinkHandler.ExistsErrorCode, (await LinkAsync(other, id, DocumentLinkKind.AnnexTo)).Error?.Code);
        Assert.Equal(ErrorType.Validation, (await LinkAsync(id, id)).Failure());
    }

    [Fact]
    public async Task Only_the_author_of_a_document_that_may_be_changed_links_it_and_only_to_what_they_see()
    {
        var sent = await RegisterAsync(submit: true, World.SignerA);
        var draft = await RegisterAsync(submit: false, World.SignerA);
        var others = (await Member(World.SignerS).SendAsync(Create([World.SignerA2], unit: World.World.SDev.Id))).Ok();

        Assert.Equal(ErrorType.NotFound, (await LinkAsync(draft, others)).Failure());
        Assert.Equal(ErrorType.NotFound, (await LinkAsync(draft, Guid.NewGuid())).Failure());
        Assert.Equal(ErrorType.NotFound, (await LinkAsync(others, draft)).Failure());
        Assert.Equal(ErrorType.Conflict, (await LinkAsync(sent, draft)).Failure());
        Assert.Equal(ErrorType.Forbidden, (await Member(World.SignerA).SendAsync(new AddDocumentLinkCommand(sent, sent, DocumentLinkKind.Related))).Failure());

        // The link of one document is not removed through another.
        var link = (await LinkAsync(draft, sent)).Ok();
        var third = await RegisterAsync(submit: false);
        Assert.Equal(ErrorType.NotFound, (await Member(World.AuthorA).SendAsync(new RemoveDocumentLinkCommand(third, link))).Failure());
    }

    [Fact]
    public async Task A_guest_changes_no_links_and_reads_only_those_to_their_documents()
    {
        var theirs = await RegisterAsync(submit: true, World.SignerB);
        var hidden = await RegisterAsync(submit: true, World.SignerA);
        var draft = await RegisterAsync(submit: false, World.SignerB);
        (await LinkAsync(draft, theirs)).Ok();
        (await LinkAsync(draft, hidden)).Ok();

        Assert.Empty((await Guest(World.SignerB).SendAsync(new ListDocumentLinksQuery(theirs))).Ok().Items);
        Assert.True((await Member(World.AuthorA).SendAsync(await SendingAsync(draft))).IsSuccess);
        var read = (await Guest(World.SignerB).SendAsync(new ListDocumentLinksQuery(draft))).Ok();
        Assert.Equal(theirs, Assert.Single(read.Items).DocumentId);
        Assert.False(read.CanEdit);
        Assert.Equal(ErrorType.Forbidden, (await Guest(World.SignerB).SendAsync(new AddDocumentLinkCommand(draft, theirs, DocumentLinkKind.AnswerTo))).Failure());
    }

    [Fact]
    public async Task Links_added_at_the_same_moment_never_pass_the_limit_of_a_document_together()
    {
        DocumentLinkKind[] kinds =
        [
            DocumentLinkKind.Replaces, DocumentLinkKind.AnnexTo, DocumentLinkKind.AnswerTo, DocumentLinkKind.SupplementTo, DocumentLinkKind.ActTo,
            DocumentLinkKind.DisagreementsTo, DocumentLinkKind.SettlementTo,
        ];
        var draft = await RegisterAsync(submit: false);
        var targets = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            targets.Add(await RegisterAsync(submit: false));
        }

        // Seven kinds of links to each of seven documents: one less than a document may have.
        var links = targets.Take(7).SelectMany(to => kinds.Select(kind => new DocumentLink(draft, to, kind, World.Clock.Now))).ToList();
        Assert.Equal(DocumentLink.MaxPerDocument - 1, links.Count);
        await FillAsync(links);

        var results = await SendAtOnceAsync(World.AuthorA, i => new AddDocumentLinkCommand(draft, targets[i], DocumentLinkKind.Related));

        AssertOneFits(results, "validation");
        Assert.Equal(DocumentLink.MaxPerDocument, await World.Db.Set<DocumentLink>().CountAsync(l => l.FromId == draft, Token));
    }

    /// <summary>
    /// What a card tells of a link.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>Its identifier, kind, direction and the other document.</returns>
    private static (Guid Id, DocumentLinkKind Kind, bool IsIncoming, Guid DocumentId) Told(DocumentLinkDto link) => (link.Id, link.Kind, link.IsIncoming, link.DocumentId);

    /// <summary>
    /// Links two documents as author A.
    /// </summary>
    /// <param name="from">The document.</param>
    /// <param name="to">The other one.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The result.</returns>
    private Task<Result<Guid>> LinkAsync(Guid from, Guid to, DocumentLinkKind kind = DocumentLinkKind.Related)
        => Member(World.AuthorA).SendAsync(new AddDocumentLinkCommand(from, to, kind));

    /// <summary>
    /// Reads the links of a document.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="id">The document.</param>
    /// <returns>The links.</returns>
    private async Task<DocumentLinksDto> LinksAsync(User user, Guid id) => (await Member(user).SendAsync(new ListDocumentLinksQuery(id))).Ok();
}
