using System.Text.RegularExpressions;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The extracted texts of documents are read in two features only: the search, which starts from the documents a person sees,
/// and the reading of a file for its card, which asks who fills it in. A third reader is a decision, made here.
/// </summary>
public sealed partial class DocumentTextBoundaryTests
{
    [Fact]
    public void Only_the_search_and_the_capture_read_the_texts_of_documents()
    {
        var separator = Path.DirectorySeparatorChar;
        string[] allowed = [$"{separator}Documents{separator}Search{separator}", $"{separator}Documents{separator}Capture{separator}", $"{separator}Migrations{separator}"];

        var reading = ServerAssemblies.SourceProjects()
            .SelectMany(ServerAssemblies.SourceFiles)
            .Where(file => !allowed.Any(folder => file.Contains(folder, StringComparison.Ordinal)))
            .Where(static file => Texts().IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName);

        Assert.Empty(reading);
    }

    /// <summary>
    /// A read of the texts: by the set of the context or by a statement.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\.DocumentTexts\b|Set<DocumentText>|\b(FROM|JOIN)\s+document_texts\b", RegexOptions.ExplicitCapture | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex Texts();
}
