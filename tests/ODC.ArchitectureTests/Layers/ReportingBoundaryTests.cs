using System.Text.RegularExpressions;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// Every workbook the cabinet makes comes from the report service (ADR 0012), so all of them have the house style and none holds a
/// formula somebody typed. Another writer of workbooks is a decision, made here.
/// </summary>
public sealed partial class ReportingBoundaryTests
{
    /// <summary>
    /// The files that write a workbook elsewhere, each with its reason.
    /// </summary>
    private static readonly Dictionary<string, string> Exceptions = new(StringComparer.Ordinal)
    {
        ["ODC.Processing.Core/Workbooks/WorkbookReader.cs"] = "Reads an import: the values go into a workbook in memory, where their number formats are applied; nobody receives it.",
    };

    [Fact]
    public void Only_the_report_service_writes_workbooks()
    {
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");
        var writers = ServerAssemblies.SourceProjects()
            .SelectMany(ServerAssemblies.SourceFiles)
            .Where(static file => WorkbookWriting().IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(src, file).Replace('\\', '/'))
            .Where(static file => !file.StartsWith("ODC.Platform/Infrastructure/Reporting/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .ToList();

        // An exception that writes none any more leaves the list.
        Assert.Equal(Exceptions.Keys.Order(StringComparer.Ordinal), writers);
    }

    /// <summary>
    /// What writes a workbook: a new one of a library or the markup of a sheet (the media type of a workbook is none of them).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"new XLWorkbook\(\)|SpreadsheetDocument\.Create\(|schemas\.openxmlformats\.org/spreadsheetml/", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 10_000)]
    private static partial Regex WorkbookWriting();
}
