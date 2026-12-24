using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ODC.ArchitectureTests.MigrationHistory;

/// <summary>
/// The assembly names the files it was built from (review R7-Z01): <see cref="MigrationAssemblyTests"/> tells the parts
/// of a released migration apart by the documents of the portable PDB, and a source may tell the compiler to record
/// another one — <c>#line 1 "&lt;id&gt;.cs"</c> before a third part of the partial class in the model snapshot's file
/// made its methods look like the migration's own. So no source of the server holds a directive that could change the
/// recorded document and no build file maps paths, names sources by hand, adds a source generator or passes the
/// compiler a response file. Nor does any source name an interceptor (<c>[InterceptsLocation]</c>, review R7-A01): from
/// any file of ODC.Web it would replace a call of a released migration, and the OpenAPI package already turns the
/// feature on for a namespace anyone may declare; no build file turns it on, or has the SDK import a file this check
/// does not read. And no source gives a name another meaning for the others (review R7-B01): a <c>global using</c>, a
/// using alias but the listed ones, or a build file's <c>&lt;Using&gt;</c> of anything but a listed namespace could turn a
/// constant a released migration names into another one, which leaves only its value in the IL
/// (<see cref="MigrationOperationsTests"/> pins the result). What a package brings is beyond this check; <see cref="MigrationAssemblyTests"/> reads the IL the
/// migrations were compiled to. The CI gate (<c>.github/migrations/compiled-sources.mjs</c>) applies the same rules to the
/// revision it judges; keep the two alike. The check reads text: a directive inside a raw string or a comment is refused
/// too, which is the safe side.
/// </summary>
public sealed partial class CompiledSourceTests
{
    /// <summary>
    /// The folder of the tools next to the solution: programs of their own, no part of the server.
    /// </summary>
    private const string ToolsFolder = "tools";

    /// <summary>
    /// Reads sources strictly: what is not UTF-8 the compiler would read by guessing, where this check would not.
    /// </summary>
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// The using aliases the server's sources use, each of its own file. A new one is added here and in the gate.
    /// </summary>
    private static readonly string[] AllowedAliases = ["P = ODC.SharedKernel.Access.Permissions"];

    /// <summary>
    /// The namespaces the build files import into every source of a project. A new one is added here and in the gate.
    /// </summary>
    private static readonly string[] AllowedUsings =
    [
        "Microsoft.AspNetCore.Builder",
        "Microsoft.AspNetCore.Hosting",
        "Microsoft.AspNetCore.Http",
        "Microsoft.AspNetCore.Routing",
        "Microsoft.Extensions.Configuration",
        "Microsoft.Extensions.DependencyInjection",
        "Microsoft.Extensions.Hosting",
        "Microsoft.Extensions.Logging",
        "System.Net.Http.Json",
        "Xunit",
        "ODC.IntegrationTests.Clients",
        "ODC.IntegrationTests.Hosting",
        "ODC.Modules.Documents.UnitTests.Support",
        "ODC.Platform.UnitTests.Support",
        "ODC.Testing.Cabinet",
        "ODC.Testing.Databases",
        "ODC.Testing.Server",
        "ODC.Testing.Tools",
    ];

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
            problems.AddRange(BuildFileProblems(Path.GetFileName(file), Utf8.GetString(File.ReadAllBytes(file))).Select(p => $"{Path.GetRelativePath(root, file)} {p}"));
        }

        // The scan found what it is for: the host's sources, its project and what every project imports.
        Assert.Contains(sources, static f => f.EndsWith($"{Path.DirectorySeparatorChar}MasterDbContextModelSnapshot.cs", StringComparison.Ordinal));
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "ODC.Web.csproj");
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "Directory.Build.props");
        Assert.Contains(buildFiles, static f => Path.GetFileName(f) == "ODC.Server.props");
        Assert.DoesNotContain(buildFiles, static f => Path.GetFileName(f) == "SampleSigner.csproj");
        Assert.True(problems.Count == 0, "The compiled server could name other files than it was built from, or run other code in a migration than its files say: " + string.Join("; ", problems));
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
    [InlineData("<InterceptorsNamespaces>$(InterceptorsNamespaces);ODC.Web</InterceptorsNamespaces>")]
    [InlineData("<interceptorspreviewnamespaces>ODC.Web</interceptorspreviewnamespaces>")]
    [InlineData("<Features>$(Features);$(Hidden)=ODC.Web</Features>")]
    [InlineData("<Exec Command=\"dotnet build -p:InterceptorsNamespaces=ODC.Web\" />")]
    [InlineData("<Output TaskParameter=\"Value\" PropertyName=\"Interceptors$(Nothing)Namespaces\" />")]
    [InlineData("<Output TaskParameter=\"Value\" PropertyName=\"&#x49;nterceptorsNamespaces\" />")]
    [InlineData("<Output TaskParameter=\"Value\" PropertyName=\"&#0000073;nterceptorsNamespaces\" />")]
    [InlineData("<Output TaskParameter=\"Lines\" ItemName=\"Compile\" />")]
    [InlineData("<CustomAfterMicrosoftCommonTargets>x.xml</CustomAfterMicrosoftCommonTargets>")]
    [InlineData("<DirectoryBuildTargetsPath>x.xml</DirectoryBuildTargetsPath>")]
    [InlineData("<AfterMicrosoftNETSdkTargets>x.xml</AfterMicrosoftNETSdkTargets>")]
    [InlineData("<CscToolPath>x</CscToolPath>")]
    [InlineData("<RoslynTargetsPath>x</RoslynTargetsPath>")]
    [InlineData("<MSBuildProjectExtensionsPath>x</MSBuildProjectExtensionsPath>")]
    [InlineData("<MSBuild Projects=\"x.xml\" />")]
    [InlineData("<Sdk Name=\"Other.Sdk\" />")]
    [InlineData("<Import Project=\"a.props\" Sdk=\"Other.Sdk\" />")]
    [InlineData("<Import Project=\"a.props\" Condition=\"'a' > 'b'\" Sdk='Other.Sdk' />")]
    [InlineData("<Import Project=\"../../tools/Hidden/a.targets\" />")]
    [InlineData("<Import Project=\"..\\..\\Tools\\a.props\" />")]
    [InlineData("<Import Project=\"$(Folder)/a.props\" />")]
    [InlineData("<Import Project=\"/elsewhere/a.props\" />")]
    [InlineData("<Import Project=\"C:\\elsewhere\\a.props\" />")]
    [InlineData("<Import Project=\"%74ools/a.props\" />")]
    [InlineData("<Import Project=\"&#116;ools/a.props\" />")]
    [InlineData("<Using Include=\"ODC.Web.Hidden\" />")]
    [InlineData("<Using Include=\"ODC.Web.Hidden\" Alias=\"ReferentialAction\" />")]
    [InlineData("<Using Include=\"Xunit\" Alias=\"ReferentialAction\" />")]
    [InlineData("<Using Include=\"Xunit\" Static=\"true\" />")]
    [InlineData("<Using Include=\"Xunit\"><Alias>ReferentialAction</Alias></Using>")]
    [InlineData("<Using Include=\"Xunit;ODC.Web.Hidden\" />")]
    [InlineData("<using Update=\"Xunit\" Alias=\"A\" />")]
    [InlineData("<Using Remove=\"System\" />")]
    [InlineData("<ItemDefinitionGroup><Using><Alias>A</Alias></Using></ItemDefinitionGroup>")]
    [InlineData("<ImplicitUsings>disable</ImplicitUsings>")]
    [InlineData("<ImplicitUsings Condition=\"'$(A)' == ''\">enable</ImplicitUsings>")]
    [InlineData("<implicitusings>false</implicitusings>")]
    [InlineData("<Import Condition='&apos;a&apos; != &apos; Project=\"a.props\"&apos;' Project=\"x.xml\" />")]
    public void A_build_file_that_could_change_what_is_compiled_is_refused(string element)
    {
        Assert.NotEmpty(BuildFileProblems("A.props", $"<Project>\n  {element}\n</Project>"));
        Assert.Empty(BuildFileProblems("A.props", "<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <Import Project=\"../../ODC.Server.props\" Condition=\"'$(A)' > '1'\" />\n  <Exec Command=\"pnpm build\"><Output TaskParameter=\"ExitCode\" PropertyName=\"ClientExitCode\" /></Exec>\n  <OutputType>Exe</OutputType>\n  <ImplicitUsings>enable</ImplicitUsings>\n  <Using Include=\"Xunit\" />\n</Project>"));
        Assert.NotEmpty(BuildFileProblems("A.props", "<Project Sdk=\"Microsoft.NET.Sdk;Other.Sdk/1.0\" />"));
        Assert.Single(BuildFileProblems("Directory.Build.rsp", string.Empty));
    }

    [Fact]
    public void An_interceptor_is_found_however_the_name_of_its_attribute_is_written()
    {
        // Review R7-A01: every form the compiler reads as the same identifier (its unicode escapes, the invisible
        // formatting characters it leaves out, a verbatim name, an alias, the attribute's own declaration).
        string[] named =
        [
            "[System.Runtime.CompilerServices.InterceptsLocation(1, \"x\")]",
            "[InterceptsLocationAttribute(1, \"x\")]",
            "[@InterceptsLocation(1, \"x\")]",
            "[\\u0049nterceptsLocation(1, \"x\")]",
            "[Intercepts\\U0000004Cocation(1, \"x\")]",
            "[Intercepts\\u004cocation(1, \"x\")]",
            "[Intercepts\u200DLocation(1, \"x\")]",
            "[Intercepts\u00ADLocation(1, \"x\")]",
            "[Intercepts\\u200DLocation(1, \"x\")]",
            "[Inter\\U0000200Cce\\u0070tsLocation(1, \"x\")]",
            "namespace System.Runtime.CompilerServices { sealed class InterceptsLocationAttribute(int version, string data) : Attribute; }",
        ];
        Assert.All(named, static n => Assert.Contains("interceptor", Assert.Single(SourceProblems(Utf8.GetBytes($"class A {{ }}\n{n}\n"))), StringComparison.Ordinal));

        // Behind a global alias it is found too, beside the alias itself.
        Assert.Contains(SourceProblems(Utf8.GetBytes("global using Other = System.Runtime.CompilerServices.InterceptsLocationAttribute;")), static p => p.Contains("interceptor", StringComparison.Ordinal));

        // EF Core's interceptors are none, and a malformed or far escape stays text.
        string[] others = ["class AuditInterceptor : SaveChangesInterceptor { }", "var a = \"\\u00\" + \"\\UFFFFFFFF\";", "// intercepts a location"];
        Assert.All(others, static o => Assert.Empty(SourceProblems(Utf8.GetBytes(o))));
    }

    [Fact]
    public void A_using_that_could_give_a_name_another_meaning_is_refused_however_it_is_written()
    {
        // Review R7-B01: every form the compiler reads as a global using or as an alias.
        string[] refused =
        [
            "global using System.Text;",
            "global using static System.Math;",
            "global /* a * b */ // c\n using\tSystem.Text;",
            "using ReferentialAction = ODC.Web.Hidden;",
            "using @ReferentialAction=ODC.Web.Hidden;",
            "using Referential\\u0041ction = ODC.Web.Hidden;",
            "using Referential\u200DAction = ODC.Web.Hidden;",
            "using unsafe Pointer = int*;",
            "using Pair = (int A, int B);",
            "using /* a */ ReferentialAction // b\r\n = ODC.Web.Hidden;",
            "using\n#nullable disable\nReferentialAction = ODC.Web.Hidden;",
            "namespace ODC.Web { using ReferentialAction = ODC.Web.Hidden; }",
            "using P = ODC.Web.Hidden;",
        ];
        Assert.All(refused, static r => Assert.Contains("mean something else", Assert.Single(SourceProblems(Utf8.GetBytes($"using System;\n{r}\nclass A {{ }}\n"))), StringComparison.Ordinal));
        Assert.Equal(2, SourceProblems("global using ReferentialAction = ODC.Web.Hidden;"u8.ToArray()).Count);

        string[] harmless =
        [
            "using System.Text;",
            "using static System.Math;",
            "using P = ODC.SharedKernel.Access.Permissions;",
            "using var stream = Open();",
            "using Stream stream = Open();",
            "await using var stream = Open();",
            "using (stream = Open()) { }",
            "using (var stream = Open()) { }",
            "var type = global::System.Type.EmptyTypes;",
            "// what a person is using = nothing",
        ];
        Assert.All(harmless, static h => Assert.Empty(SourceProblems(Utf8.GetBytes(h))));

        // A comment that reads like one is refused as well: the check reads text.
        Assert.Single(SourceProblems(Utf8.GetBytes("// " + refused[3])));
    }

    /// <summary>
    /// What in a source could make the compiler record another file than the source, or a migration run other code than
    /// its own (an interceptor, its name read as the compiler reads identifiers) or mean another thing by a name.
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

        var identifiers = FormattingPattern().Replace(EscapePattern().Replace(text, static m => ((char)int.Parse(m.Groups["code"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)).ToString()), string.Empty);
        if (identifiers.Contains("InterceptsLocation", StringComparison.Ordinal))
        {
            problems.Add("names InterceptsLocation: an interceptor could replace a call of a migration");
        }

        if (GlobalUsingPattern().IsMatch(identifiers))
        {
            problems.Add("holds a global using: a name of every source of the project could mean something else");
        }

        problems.AddRange(UsingAliasPattern().Matches(identifiers)
            .Select(static m => $"{m.Groups["alias"].Value} = {WhiteSpacePattern().Replace(m.Groups["target"].Value, " ").Trim()}")
            .Where(static a => !AllowedAliases.Contains(a, StringComparer.Ordinal))
            .Select(static a => $"holds the using alias \"{a}\": a name could mean something else than it says"));

        return problems;
    }

    /// <summary>
    /// What in a build file could change the files the compiler reads or records, or turn interceptors on. A character
    /// reference (<c>&amp;#73;</c>) is read as the character it stands for.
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

        var read = ReferencePattern().Replace(text, static m =>
        {
            var code = m.Groups["hex"].Success
                ? int.Parse(m.Groups["hex"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture)
                : int.Parse(m.Groups["number"].Value, CultureInfo.InvariantCulture);

            // A quote or a bracket written as a reference is part of a value: it ends neither the value nor the tag.
            return Rune.IsValid(code) && code is not ('"' or '\'' or '<' or '>') ? new Rune(code).ToString() : m.Value;
        });
        var problems = ForbiddenInBuildFilesPattern().Matches(read).Select(static m => $"holds {m.Value}").ToList();
        problems.AddRange(ImportPattern().Matches(read)
            .Where(static m => !ImportsCheckedFiles(m.Value))
            .Select(static m => $"imports a file that is no .props or .targets of the repository: {m.Value}"));
        problems.AddRange(UsingItemPattern().Matches(read)
            .Where(static m => !AllowedUsings.Contains(ListedUsingPattern().Match(m.Value).Groups["namespace"].Value, StringComparer.Ordinal))
            .Select(static m => $"gives every source a using this check does not list, or an alias: {m.Value}"));
        if (read.Replace("<ImplicitUsings>enable</ImplicitUsings>", string.Empty, StringComparison.Ordinal).Contains("ImplicitUsings", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add("changes the implicit usings (ImplicitUsings)");
        }

        return problems;
    }

    /// <summary>
    /// Whether an import names build files this check reads: a <c>.props</c> or <c>.targets</c> file by a relative path
    /// written out (no property, wildcard or escape that would make it another one) outside the tools' folder.
    /// </summary>
    /// <param name="element">The import's tag.</param>
    /// <returns><see langword="true"/> when every file it names is one.</returns>
    private static bool ImportsCheckedFiles(string element)
    {
        var projects = ImportedProjectPattern().Matches(element).Select(static m => m.Groups["project"].Value).ToList();
        return projects.Count > 0 && projects.TrueForAll(static p => ImportedFilePattern().IsMatch(p)
            && !p.Split('/', '\\').Contains(ToolsFolder, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The MSBuild and response files of the repository as they lie on this disk, wherever they are — an import may name
    /// any of them —, but those of the tools, which are no part of the server.
    /// </summary>
    /// <param name="root">The repository's root.</param>
    /// <returns>The files.</returns>
    private static List<string> BuildFiles(string root)
    {
        string[] endings = ["proj", ".props", ".targets", ".user", ".projitems", ".pubxml", ".rsp"];
        var files = new List<string>();
        var folders = new Stack<string>([root]);
        while (folders.TryPop(out var folder))
        {
            files.AddRange(Directory.EnumerateFiles(folder).Where(f => endings.Any(e => f.EndsWith(e, StringComparison.OrdinalIgnoreCase))));
            foreach (var inner in Directory.EnumerateDirectories(folder))
            {
                // What git ignores (built, installed, of the tools a developer uses) is no file of the repository.
                var isTools = folder == root && Path.GetFileName(inner) == ToolsFolder;
                if (!isTools && Path.GetFileName(inner) is not ("bin" or "obj" or "node_modules" or "TestResults" or "artifacts" or "publish" or "App_Data" or ".git" or ".claude" or ".vs" or ".idea"))
                {
                    folders.Push(inner);
                }
            }
        }

        return files;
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
    /// A unicode escape of an identifier (<c>\u0049</c>, <c>\U00000049</c>); C# knows no identifier character beyond U+FFFF.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\\(?:u|U0000)(?<code>[0-9A-Fa-f]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex EscapePattern();

    /// <summary>
    /// The invisible formatting characters an identifier may hold and the compiler leaves out of its name.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\p{Cf}", RegexOptions.CultureInvariant)]
    private static partial Regex FormattingPattern();

    /// <summary>
    /// A using directive for the whole project: what stands between its two words may be white space, comments and
    /// directives.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"(?<![\p{L}\p{N}_@.])global(?:[\s\u0085\u001A]|/\*(?:[^*]|\*(?!/))*\*/|(?://|#)[^\r\n\u0085\u2028\u2029]*(?![^\r\n\u0085\u2028\u2029]))+using(?![\p{L}\p{N}_])", RegexOptions.CultureInvariant)]
    private static partial Regex GlobalUsingPattern();

    /// <summary>
    /// A using alias, up to its end: a <c>using</c> statement or declaration has no <c>=</c> right after one name.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(
        @"(?<![\p{L}\p{N}_@.])using(?:[\s\u0085\u001A]|/\*(?:[^*]|\*(?!/))*\*/|(?://|#)[^\r\n\u0085\u2028\u2029]*(?![^\r\n\u0085\u2028\u2029]))+"
        + @"(?:unsafe(?:[\s\u0085\u001A]|/\*(?:[^*]|\*(?!/))*\*/|(?://|#)[^\r\n\u0085\u2028\u2029]*(?![^\r\n\u0085\u2028\u2029]))+)?"
        + @"@?(?<alias>[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{N}\p{Mn}\p{Mc}\p{Pc}]*)"
        + @"(?:[\s\u0085\u001A]|/\*(?:[^*]|\*(?!/))*\*/|(?://|#)[^\r\n\u0085\u2028\u2029]*(?![^\r\n\u0085\u2028\u2029]))*=(?![=>])(?<target>[^;]*)",
        RegexOptions.CultureInvariant)]
    private static partial Regex UsingAliasPattern();

    /// <summary>
    /// A run of white space.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhiteSpacePattern();

    /// <summary>
    /// The tag of a using a build file gives every source, up to its end.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"<\s*Using\b(?:""[^""]*""|'[^']*'|[^>""'])*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UsingItemPattern();

    /// <summary>
    /// The only form of it that passes: one namespace and nothing else, neither an alias nor metadata inside.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^<Using\s+Include\s*=\s*""(?<namespace>[\w.]+)""\s*/\z", RegexOptions.CultureInvariant)]
    private static partial Regex ListedUsingPattern();

    /// <summary>
    /// A character reference of XML.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex("&#(?:x0*(?<hex>[0-9a-f]{1,6})|0*(?<number>[0-9]{1,7}));", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ReferencePattern();

    /// <summary>
    /// What a build file may not hold: a path map, a response file, a source named by hand or put out by a task, a
    /// source generator, a compiler call, a build or a task of its own, the namespaces of interceptors or other features
    /// of the compiler, a property whose name is computed or names a build file for the SDK to import, another MSBuild
    /// SDK than .NET's, a document type (its entities hide elements).
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(
        @"PathMap|ResponseFile|OutputItemType|Interceptors\w*Namespaces"
        + @"|<\s*(?:Compile|Analyzer|Csc\w*|CreateItem|UsingTask|MSBuild(?:\w*Path\w*)?|Features|Sdk)\b"
        + @"|<\s*Output\b(?:""[^""]*""|'[^']*'|[^>""'])*?\s(?:ItemName\s*=|PropertyName\s*=(?!\s*(?:""\w+""|'\w+')))"
        + @"|<\s*(?:\w*(?:Targets|Props)(?:Path|File)?|AdditionalImport|Roslyn\w*)(?![\w.])"
        + @"|\sSdk\s*=(?!\s*(?:""Microsoft\.NET\.Sdk(?:\.Web)?""|'Microsoft\.NET\.Sdk(?:\.Web)?'))"
        + @"|<!\s*(?:DOCTYPE|ENTITY)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ForbiddenInBuildFilesPattern();

    /// <summary>
    /// The tag of an import up to its end: an attribute's value may hold <c>&gt;</c>.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"<\s*Import\b(?:""[^""]*""|'[^']*'|[^>""'])*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImportPattern();

    /// <summary>
    /// A file an import names.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"\bProject\s*=\s*(?:""(?<project>[^""]*)""|'(?<project>[^']*)')", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImportedProjectPattern();

    /// <summary>
    /// The path of a file an import may name: relative and written out.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^(?:[\w.-]+[\\/])*[\w.-]+\.(?:props|targets)\z", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ImportedFilePattern();
}
