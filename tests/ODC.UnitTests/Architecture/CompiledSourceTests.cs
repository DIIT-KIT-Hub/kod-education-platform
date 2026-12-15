using System.Text;
using System.Text.RegularExpressions;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The assembly names the files it was built from (review R7-Z01): <see cref="MigrationAssemblyTests"/> tells the parts
/// of a released migration apart by the documents of the portable PDB, and a source may tell the compiler to record
/// another one — <c>#line 1 "&lt;id&gt;.cs"</c> before a third part of the partial class in the model snapshot's file
/// made its methods look like the migration's own. So no source of the server holds a directive that could change the
/// recorded document and no build file maps paths, names sources by hand, adds a source generator or passes the
/// compiler a response file. The CI gate (<c>.github/migrations/compiled-sources.mjs</c>) applies the same rules to the
/// revision it judges; keep the two alike. The check reads text: a directive inside a raw string or a comment is refused
/// too, which is the safe side.
/// </summary>
public sealed partial class CompiledSourceTests
{
    /// <summary>
    /// Reads sources strictly: what is not UTF-8 the compiler would read by guessing, where this check would not.
    /// </summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    [Fact]
    public void No_source_and_no_build_file_of_the_server_makes_the_assembly_name_other_files()
    {
        var root = ServerAssemblies.RepositoryRoot();
        var problems = new List<string>();
        var sources = ServerAssemblies.SourceProjects().SelectMany(ServerAssemblies.SourceFiles).ToList();
        foreach (var file in sources)
        {
            var name = Path.GetRelativePath(root, file);
            if (new FileInfo(file).LinkTarget is not null)
            {
                problems.Add($"{name} is a link to another file");
            }

            problems.AddRange(SourceProblems(File.ReadAllBytes(file)).Select(p => $"{name} {p}"));
        }

        var buildFiles = BuildFiles(root);
        foreach (var file in buildFiles)
        {
            problems.AddRange(BuildFileProblems(Path.GetFileName(file), File.ReadAllText(file)).Select(p => $"{Path.GetRelativePath(root, file)} {p}"));
        }

        // The scan found what it is for: the host's sources, its project and what every project imports.
        Assert.Contains(sources, static f => f.EndsWith($"{Path.DirectorySeparatorChar}MasterDbContextModelSnapshot.cs", StringComparison.Ordinal));
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "ODC.Web.csproj");
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "Directory.Build.props");
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "ODC.Server.props");
        Assert.True(problems.Count == 0, "The compiled server could name other files than it was built from: " + string.Join("; ", problems));
    }

    [Fact]
    public void A_directive_that_could_name_another_file_is_refused_wherever_a_line_begins()
    {
        // Every form the compiler obeys, measured with csc 11.0.101 (the white space it skips, the ends of a line).
        string[] directives =
        [
            "#line 1 \"x.cs\"",
            "\t #line 1 \"x.cs\"",
            "# \t line 1 \"x.cs\"",
            "\u00A0#\u3000line 1 \"x.cs\"",
            "\v\f#line 1 \"x.cs\"",
            "\u001A#line 1 \"x.cs\"",
            "\uFEFF#line 1 \"x.cs\"",
            "#line (1,1)-(2,2) \"x.cs\"",
            "#line hidden",
            "#pragma checksum \"x.cs\" \"{8829d00f-11b8-4213-878b-770e8597ac16}\" \"00\"",
            "#r \"x.dll\"",
            "#:property PathMap=a=b",
            "#",
        ];
        string[] starts = [string.Empty, "class A { }\n", "class A { }\r\n", "class A { }\r", "class A { }\u0085", "class A { }\u2028", "class A { }\u2029"];

        foreach (var source in directives.SelectMany(d => starts.Select(s => $"{s}{d}\nclass B {{ }}\n")))
        {
            Assert.Single(SourceProblems(Utf8.GetBytes(source)));
        }
    }

    [Fact]
    public void Harmless_directives_pass_and_a_source_in_another_encoding_is_refused()
    {
        const string Harmless = """
            # nullable disable
            #pragma warning disable RS0030 // reason
            #region Parts
            #if DEBUG
            #elif X
            #else
            #endif
            #endregion
            var a = "#line 1"; // #line 1
            """;

        Assert.Empty(SourceProblems(Utf8.GetBytes(Harmless)));
        Assert.Single(SourceProblems(Utf8.GetBytes("#pragma warnings")));
        Assert.Single(SourceProblems(Encoding.Unicode.GetBytes("\uFEFF#line 1 \"x.cs\"")));
        Assert.Contains(SourceProblems(Encoding.Unicode.GetBytes("#line 1 \"x.cs\"")), static p => p.Contains("U+0000", StringComparison.Ordinal));
        Assert.Single(SourceProblems([0xA0, (byte)'#', (byte)'l']));
    }

    [Theory]
    [InlineData("<PathMap>a=b</PathMap>")]
    [InlineData("<pathmap>a=b</pathmap>")]
    [InlineData("<CompilerResponseFile>x.rsp</CompilerResponseFile>")]
    [InlineData("<Compile Include=\"../x.txt\" />")]
    [InlineData("<compile\n Update=\"x\" />")]
    [InlineData("<Analyzer Include=\"g.dll\" />")]
    [InlineData("<ProjectReference Include=\"g.csproj\" OutputItemType=\"Analyzer\" />")]
    [InlineData("<Csc Sources=\"x\" />")]
    [InlineData("<UsingTask TaskName=\"x\" />")]
    [InlineData("<!DOCTYPE p>")]
    [InlineData("<Import Project=\"x.xml\" />")]
    [InlineData("<Import Project='*' />")]
    [InlineData("<Import Sdk=\"x\" />")]
    public void A_build_file_that_could_change_what_is_compiled_is_refused(string element)
    {
        Assert.NotEmpty(BuildFileProblems("A.props", $"<Project>\n  {element}\n</Project>"));
        Assert.Empty(BuildFileProblems("A.props", "<Project>\n  <Import Project=\"../../ODC.Server.props\" />\n  <Exec Command=\"pnpm build\" />\n</Project>"));
        Assert.Single(BuildFileProblems("Directory.Build.rsp", string.Empty));
    }

    /// <summary>
    /// What in a source could make the compiler record another file than the source.
    /// </summary>
    /// <param name="content">The source's bytes.</param>
    /// <returns>A description of each problem.</returns>
    private static List<string> SourceProblems(byte[] content)
    {
        string text;
        try
        {
            text = Utf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return ["is not UTF-8"];
        }

        var problems = DirectivePattern().Matches(text)
            .Select(static m => m.Groups["directive"].Value.TrimEnd())
            .Where(static d => !HarmlessPattern().IsMatch(d))
            .Select(static d => $"holds the directive \"#{d}\"")
            .ToList();
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            problems.Add("is not plain UTF-8 text (it holds U+0000)");
        }

        return problems;
    }

    /// <summary>
    /// What in a build file could change the files the compiler reads or records.
    /// </summary>
    /// <param name="name">The file's name.</param>
    /// <param name="text">Its content.</param>
    /// <returns>A description of each problem.</returns>
    private static List<string> BuildFileProblems(string name, string text)
    {
        if (name.EndsWith(".rsp", StringComparison.OrdinalIgnoreCase))
        {
            return ["is a response file: it passes arguments to the build unseen"];
        }

        var problems = ForbiddenInBuildFilesPattern().Matches(text).Select(static m => $"holds {m.Value}").ToList();
        problems.AddRange(ImportPattern().Matches(text)
            .Where(static m => !ImportedFilePattern().IsMatch(m.Groups["project"].Value))
            .Select(static m => $"imports a file that is no .props or .targets: {m.Value}"));
        return problems;
    }

    /// <summary>
    /// The MSBuild and response files that decide how the server is built, as they lie on this disk: next to the
    /// solution, in the folders of the projects and in those between.
    /// </summary>
    /// <param name="root">The repository's root.</param>
    /// <returns>The files.</returns>
    private static List<string> BuildFiles(string root)
    {
        string[] endings = ["proj", ".props", ".targets", ".user", ".projitems", ".rsp"];
        string[] folders = [root, Path.Combine(root, "src"), Path.Combine(root, "src", "Modules"), .. ServerAssemblies.SourceProjects(), Path.Combine(root, "tests"), .. Directory.EnumerateDirectories(Path.Combine(root, "tests"))];
        return folders
            .SelectMany(static f => Directory.EnumerateFiles(f))
            .Where(f => endings.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// A directive: the first thing on a line (the line ends of C#) that begins with <c>#</c>, with the white space C#
    /// allows around it — Ctrl+Z and the byte order mark included, as the compiler reads them.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"(?:^|[\r\n\u0085\u2028\u2029])[\p{Zs}\t\v\f\uFEFF\u001A]*#[\p{Zs}\t\v\f\uFEFF\u001A]*(?<directive>[^\r\n\u0085\u2028\u2029]*)", RegexOptions.CultureInvariant)]
    private static partial Regex DirectivePattern();

    /// <summary>
    /// The directives that change no document.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^(?:if|elif|else|endif|define|undef|region|endregion|nullable|error|warning|pragma[\p{Zs}\t\v\f\uFEFF\u001A]+warning)(?![\p{L}\p{N}_])", RegexOptions.CultureInvariant)]
    private static partial Regex HarmlessPattern();

    /// <summary>
    /// What a build file may not hold: a path map, a response file, a source named by hand, a source generator, a
    /// compiler call or a task of its own, a document type (its entities hide elements).
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"PathMap|ResponseFile|OutputItemType|<\s*(?:Compile|Analyzer|Csc|CreateItem|UsingTask)\b|<!\s*(?:DOCTYPE|ENTITY)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenInBuildFilesPattern();

    /// <summary>
    /// An import of a build file, with the file it names.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"<\s*Import\b(?:[^>]*?\bProject\s*=\s*(?:""(?<project>[^""]*)""|'(?<project>[^']*)'))?[^>]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImportPattern();

    /// <summary>
    /// A file an import may name: one this check reads too.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^[^*?]+\.(?:props|targets)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImportedFilePattern();
}
