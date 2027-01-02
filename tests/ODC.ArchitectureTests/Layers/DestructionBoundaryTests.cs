using System.Text.RegularExpressions;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// A document somebody signed leaves the database in one way only: by an act of destruction. What deletes documents is
/// listed here, so is whoever calls the destruction and every entity whose files it must find.
/// </summary>
public sealed partial class DestructionBoundaryTests
{
    [Fact]
    public void Documents_are_deleted_only_by_the_listed_sources()
    {
        // The two handlers refuse whatever a signature stands on (Document.CanBeDeleted, an annex of a draft).
        var deleting = Sources()
            .Where(static file => DeletedDocuments().IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["DeleteDocumentHandler.cs", "DocumentDestruction.cs", "RemoveAnnexHandler.cs"], deleting);
    }

    [Fact]
    public void Only_the_background_service_destroys_documents()
    {
        var naming = Sources()
            .Where(static file => File.ReadLines(file).Any(static line => !line.TrimStart().StartsWith("///", StringComparison.Ordinal) && line.Contains("DocumentDestruction", StringComparison.Ordinal)))
            .Select(Path.GetFileName)
            .Order(StringComparer.Ordinal);

        Assert.Equal(["CaseFileServices.cs", "DestructionService.cs", "DocumentDestruction.cs"], naming);
    }

    [Fact]
    public void Every_entity_with_a_stored_file_is_known_to_the_destruction()
    {
        // A new one here: DestroyedFiles.KeysOf must list its file when it belongs to a document, and
        // DocumentFiles.FindUsedAsync must ask it when it may share a file with one.
        var holding = typeof(Document).Assembly.GetTypes()
            .SelectMany(static type => type.GetProperties())
            .Where(static property => property.PropertyType == typeof(StoredFile) && property.DeclaringType!.Namespace!.EndsWith(".Domain", StringComparison.Ordinal))
            .Select(static property => $"{property.DeclaringType!.Name}.{property.Name}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "AnnulledSignature.File",
                "AnnulledSignature.SignedFile",
                "Document.File",
                "DocumentImport.Container",
                "DocumentSignature.File",
                "DocumentTemplate.File",
                "EuropeanReport.File",
                "SentVersion.File",
                "SignedFile.Signature",
                "SignedFileOriginal.File",
            ],
            holding);
    }

    /// <summary>
    /// The sources of the server but the migrations.
    /// </summary>
    /// <returns>The files.</returns>
    private static IEnumerable<string> Sources()
        => ServerAssemblies.SourceProjects()
            .SelectMany(ServerAssemblies.SourceFiles)
            .Where(static file => !file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

    /// <summary>
    /// A deletion of documents: from the set of the context, or by a statement.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\.Documents\.Remove(Range)?\(|\bdb\.Documents\.[^;]*\.ExecuteDelete|DELETE\s+FROM\s+documents\b", RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex DeletedDocuments();
}
