using System.Data;
using ODC.Modules.Documents.Documents.Queries.GetDocument;
using ODC.Modules.Documents.Documents.Queries.ListDocuments;

namespace ODC.Modules.Documents.UnitTests.Documents;

/// <summary>
/// A document is read with its three collections as separate statements (one joined query would repeat the rows of one
/// collection for each row of the others) in one snapshot of the database, and a read of one collection stays a single
/// statement.
/// </summary>
/// <param name="database">The PostgreSQL test database of the class.</param>
public sealed class DocumentReadTests(PostgresDatabase database) : DocumentTestBase(database), IClassFixture<PostgresDatabase>
{
    /// <summary>
    /// The tables of the document's collections.
    /// </summary>
    private static readonly string[] Collections = ["document_signers", "document_signatures", "annulled_signatures"];

    [Fact]
    public async Task A_document_with_three_collections_is_read_in_parts_inside_one_repeatable_read_snapshot()
    {
        var id = await CreateAsync(submit: true);
        var sql = new SqlRecorder();
        using var db = World.OpenContext(sql);

        var details = (await World.As(World.AuthorA, db).SendAsync(new GetDocumentQuery(id))).Ok();

        Assert.Equal(2, details.Participants().Count);

        // The check of the access answers one value and joins no collection: its sub-queries multiply nothing.
        var reads = sql.Executions
            .Where(static e => e.Text.Contains("FROM documents", StringComparison.Ordinal) && !e.Text.StartsWith("SELECT EXISTS", StringComparison.Ordinal))
            .ToList();

        // Never two collections in one statement (their product), and every part in the same transaction.
        Assert.All(reads, static e => Assert.True(Collections.Count(c => e.Text.Contains(c, StringComparison.Ordinal)) <= 1, e.Text));
        foreach (var collection in Collections)
        {
            Assert.Contains(reads, e => e.Text.Contains(collection, StringComparison.Ordinal));
        }

        var parts = reads.Where(static e => e.Isolation is not null).ToList();
        Assert.True(parts.Count >= 4, $"the document and its three collections in the snapshot, got {parts.Count}");
        Assert.All(parts, static e => Assert.Equal(IsolationLevel.RepeatableRead, e.Isolation));
    }

    [Fact]
    public async Task Reading_a_list_of_one_kind_of_row_is_not_wrapped_in_a_transaction()
    {
        await CreateAsync(submit: true);
        var sql = new SqlRecorder();
        using var db = World.OpenContext(sql);

        _ = await World.As(World.AuthorA, db).SendAsync(new ListDocumentsQuery());

        Assert.All(sql.Executions, static e => Assert.Null(e.Isolation));
    }
}
