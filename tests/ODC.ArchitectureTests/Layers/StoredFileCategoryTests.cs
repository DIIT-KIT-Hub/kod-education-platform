using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Modules;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The platform deletes every stored file its module does not name (<see cref="StoredFileOrphanService"/>), so each category
/// is spoken for by one module (or by the platform, for the files of its own tables) and every column that holds a storage key is known.
/// </summary>
public sealed partial class StoredFileCategoryTests
{
    [Fact]
    public async Task Every_storage_category_is_spoken_for_by_exactly_one_module()
    {
        await using var pipeline = new RealPipeline();
        var spoken = pipeline.App.Services.GetServices<IStoredFileReferences>().SelectMany(static r => r.Categories).Order(StringComparer.Ordinal).ToList();
        var declared = ServerAssemblies.Types()
            .Where(static t => t.Namespace?.StartsWith("ODC.Modules.", StringComparison.Ordinal) == true || t.Namespace?.StartsWith("ODC.Platform.", StringComparison.Ordinal) == true)
            .SelectMany(static t => t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            .Where(static f => f is { IsLiteral: true, Name: "Category" or "StorageCategory" or "SignatureCategory" } && f.FieldType == typeof(string))
            .Select(static f => (string)f.GetRawConstantValue()!)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["chats", "documents", "jobs", "signatures", "signed", "templates", "tickets"], spoken);
        Assert.Equal(spoken, declared);
        Assert.Empty(ModuleCatalog.All.SelectMany(static m => m.Data.PlatformFileCategories).Except(spoken));
    }

    [Fact]
    public void A_category_is_named_by_its_constant()
    {
        // A name written out where a file is stored would be known to nobody, and its files never swept.
        var literal = ServerAssemblies.SourceProjects()
            .SelectMany(ServerAssemblies.SourceFiles)
            .Where(static file => LiteralCategory().IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName);

        Assert.Empty(literal);
    }

    [Fact]
    public void Every_column_with_a_storage_key_is_known()
    {
        // A new one here: IStoredFileReferences.FindAsync of its module must ask it, or its files go a month after they were stored.
        Assert.Equal(
            ["ticket_attachments.storage_key", "ticket_attachments.thumbnail_key"],
            KeyColumns(new MasterDbContext(Options<MasterDbContext>())));
        Assert.Equal(
            [
                "annulled_signatures.file_storage_key",
                "annulled_signatures.signed_file_storage_key",
                "background_jobs.result_storage_key",
                "background_jobs.source_storage_key",
                "case_evidence_files.storage_key",
                "chat_attachments.storage_key",
                "chat_attachments.thumbnail_key",
                "destroyed_files.storage_key",
                "document_import_reports.file_storage_key",
                "document_imports.file_storage_key",
                "document_sent_versions.file_storage_key",
                "document_signatures.file_storage_key",
                "document_templates.file_storage_key",
                "documents.file_storage_key",
                "long_term_copies.previous_storage_key",
                "long_term_copies.storage_key",
                "signed_file_originals.file_storage_key",
                "signed_files.file_storage_key",
            ],
            KeyColumns(new OrganizationDbContext(Options<OrganizationDbContext>())));
    }

    /// <summary>
    /// The columns of a database that hold storage keys.
    /// </summary>
    /// <param name="context">A context of the database (no connection is opened).</param>
    /// <returns>The tables with their columns, in order.</returns>
    private static List<string> KeyColumns(DbContext context)
    {
        using (context)
        {
            return
            [
                .. context.Model.GetRelationalModel().Tables
                    .SelectMany(static t => t.Columns.Select(column => (Table: t.Name, Column: column.Name)))
                    .Where(static c => c.Column.EndsWith("storage_key", StringComparison.Ordinal) || c.Column.EndsWith("thumbnail_key", StringComparison.Ordinal))
                    .Select(static c => $"{c.Table}.{c.Column}")
                    .Order(StringComparer.Ordinal),
            ];
        }
    }

    /// <summary>
    /// The options of a context on PostgreSQL, never connected.
    /// </summary>
    /// <typeparam name="TContext">The context.</typeparam>
    /// <returns>The options.</returns>
    private static DbContextOptions<TContext> Options<TContext>()
        where TContext : DbContext
        => new DbContextOptionsBuilder<TContext>().UseNpgsql("Host=localhost;Database=odc_never_opened").UseSnakeCaseNamingConvention().Options;

    /// <summary>
    /// A file stored under a category written out as text.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\.SaveAsync\([^;]{0,200}?,\s*""[a-z]+""\s*,", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5_000)]
    private static partial Regex LiteralCategory();
}
