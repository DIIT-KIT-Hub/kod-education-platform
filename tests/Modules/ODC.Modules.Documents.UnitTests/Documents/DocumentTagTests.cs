using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Queries.ListDocumentTags;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// The tags of documents: how they are kept, suggested and searched by, and that nobody learns a tag of a document they
/// do not see.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentTagTests(PostgresDatabase database) : DocumentCardTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public void Tags_are_trimmed_and_each_is_kept_once()
        => Assert.Equal(["оренда", "два слова"], DocumentTag.Read([" оренда ", "ОРЕНДА", "два   слова", " "]));

    [Fact]
    public void Too_many_tags_and_a_tag_too_long_are_refused()
    {
        Assert.Throws<DomainException>(static () => DocumentTag.Read([.. Enumerable.Range(0, DocumentTag.MaxPerDocument + 1).Select(static n => $"тег {n}")]));
        Assert.Throws<DomainException>(static () => DocumentTag.Read([new string('а', DocumentTag.MaxLength + 1)]));
        Assert.Single(DocumentTag.Read([new string('а', DocumentTag.MaxLength)]));
    }

    [Fact]
    public async Task The_author_sets_the_tags_and_a_later_save_replaces_them()
    {
        var id = await TaggedAsync(submit: false, World.SignerA, "оренда", "Акт");
        Assert.Equal(["Акт", "оренда"], (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Tags);

        Assert.True((await Member(World.AuthorA).SendAsync(DocumentChange.Of(id, World, BuiltInDocumentTypes.Order) with { Tags = ["ОРЕНДА", "склад"] })).IsSuccess);
        Assert.Equal(["оренда", "склад"], (await Member(World.AuthorA).SendAsync(new GetDocumentQuery(id))).Ok().Tags);
    }

    [Fact]
    public async Task The_register_finds_the_documents_that_have_every_tag_whatever_their_case()
    {
        var both = await TaggedAsync(submit: false, World.SignerA, "оренда", "склад");
        var one = await TaggedAsync(submit: false, World.SignerA, "оренда");

        Assert.Equal(new[] { both, one }.Order(), (await FindAsync(World.AuthorA, "Оренда")).Order());
        Assert.Equal([both], await FindAsync(World.AuthorA, "оренда", "СКЛАД"));
        Assert.Empty(await FindAsync(World.AuthorA, "оренда", "архів"));
        var rows = (await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { Tags = ["склад"] })).Ok().Items;
        Assert.Equal(["оренда", "склад"], Assert.Single(rows).Tags);
    }

    [Fact]
    public async Task A_type_and_the_tags_narrow_the_register_together()
    {
        var order = await TaggedAsync(submit: false, World.SignerA, "оренда");
        (await Member(World.AuthorA).SendAsync(Create([World.SignerA]) with { DocumentTypeId = BuiltInDocumentTypes.Letter, Tags = ["оренда"] })).Ok();

        var found = (await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { TypeId = BuiltInDocumentTypes.Order, Tags = ["оренда"] })).Ok().Items;
        Assert.Equal(order, Assert.Single(found).Id);
        Assert.Empty((await Member(World.AuthorA).SendAsync(new ListDocumentsQuery { TypeId = Guid.NewGuid() })).Ok().Items);
    }

    [Fact]
    public async Task Tags_are_suggested_by_their_beginning_from_the_documents_the_person_sees()
    {
        await TaggedAsync(submit: true, World.SignerA, "оренда", "організація");
        await TaggedAsync(submit: true, World.SignerA, "оренда", "50%");
        await TaggedAsync(submit: true, World.SignerA2, "орієнтир");

        Assert.Equal(["оренда", "організація"], await SuggestAsync(World.SignerA, "ОР"));
        Assert.Equal(["оренда", "організація", "орієнтир"], (await SuggestAsync(World.AuthorA, "ор")).Order(StringComparer.Ordinal));
        Assert.Equal("оренда", (await SuggestAsync(World.AuthorA, null))[0]);
        Assert.Empty(await SuggestAsync(World.AuthorA, "%"));
        Assert.Equal(["50%"], await SuggestAsync(World.AuthorA, "50%"));
        Assert.Empty(await Guest(World.SignerB).SendAsync(new ListDocumentTagsQuery("ор")));
    }

    [Fact]
    public async Task A_tag_added_while_a_document_is_corrected_is_not_the_signer_s_to_learn()
    {
        var id = await TaggedAsync(submit: true, World.SignerA, "оренда");
        await RefuseAsync(id, World.SignerA);
        Assert.True((await Member(World.AuthorA).SendAsync(DocumentChange.Of(id, World, BuiltInDocumentTypes.Order) with { Tags = ["таємний"] })).IsSuccess);

        Assert.Empty(await SuggestAsync(World.SignerA, "та"));
        Assert.Empty(await FindAsync(World.SignerA, "таємний"));
        Assert.Equal([id], await FindAsync(World.SignerA, "оренда"));
        Assert.Equal(["оренда"], Assert.Single((await Member(World.SignerA).SendAsync(new ListDocumentsQuery())).Ok().Items).Tags);
        Assert.Equal([id], await FindAsync(World.AuthorA, "таємний"));
    }

    [Fact]
    public async Task The_export_has_the_tags_and_the_audit_only_their_number()
    {
        await TaggedAsync(submit: true, World.SignerA, "оренда", "склад");

        var file = (await Member(World.AuditorB).SendAsync(new ExportDocumentsQuery(new ListDocumentsQuery { Tags = ["оренда"] }, RegisterFormat.Csv))).Ok();
        await using var content = file.Content;
        using var reader = new StreamReader(content);
        Assert.Contains("оренда, склад", await reader.ReadToEndAsync(Token), StringComparison.Ordinal);
        Assert.DoesNotContain(World.Audit.Entries, static e => e.Details?.Contains("оренда", StringComparison.Ordinal) == true);
    }

    /// <summary>
    /// Registers an order with tags.
    /// </summary>
    /// <param name="submit">Whether to send it.</param>
    /// <param name="signer">The signer.</param>
    /// <param name="tags">The tags.</param>
    /// <returns>The document.</returns>
    private async Task<Guid> TaggedAsync(bool submit, User signer, params string[] tags)
        => (await Member(World.AuthorA).SendAsync(Create([signer], submit) with { Tags = tags })).Ok();

    /// <summary>
    /// Finds documents by tags.
    /// </summary>
    /// <param name="user">Who looks.</param>
    /// <param name="tags">The tags.</param>
    /// <returns>The documents.</returns>
    private async Task<IReadOnlyList<Guid>> FindAsync(User user, params string[] tags)
        => [.. (await Member(user).SendAsync(new ListDocumentsQuery { Tags = tags })).Ok().Items.Select(static d => d.Id)];

    /// <summary>
    /// Asks for suggestions.
    /// </summary>
    /// <param name="user">Who types.</param>
    /// <param name="term">The beginning.</param>
    /// <returns>The tags.</returns>
    private Task<IReadOnlyList<string>> SuggestAsync(User user, string? term) => Member(user).SendAsync(new ListDocumentTagsQuery(term));
}
