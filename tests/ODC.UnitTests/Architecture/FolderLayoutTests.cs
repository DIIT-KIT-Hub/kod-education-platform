using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Domain;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The folders of the server (docs/ARCHITECTURE.md, "Folders"): a namespace follows its folder; a module's root holds its
/// module class, its feature folders and <c>PublicApi</c> (what implements its contracts); a feature folder holds
/// slices (<c>Commands/&lt;UseCase&gt;</c>, <c>Queries/&lt;UseCase&gt;</c>), folders of one kind (<c>Dtos</c>,
/// <c>Domain</c>, <c>Persistence</c>, <c>Services</c>, <c>EventHandlers</c>, <c>Controllers</c>, <c>Options</c>) and
/// sub-features laid out the same way, never a loose file; a contracts project groups its types into <c>Dtos</c>,
/// <c>Events</c>, <c>Queries</c> and <c>Services</c>; every type of a module sits in the folder of its kind; and a
/// folder of the shared kernel, the platform or the host holds files or folders, never both (<c>Program.cs</c> and a
/// layer's <c>DependencyInjection.cs</c> aside). The test projects follow the same two rules: a namespace is the
/// assembly and its folders, and a folder holds files or folders, never both (the project's root holds no code).
/// </summary>
public sealed partial class FolderLayoutTests
{
    /// <summary>
    /// The folders of one kind a feature may hold.
    /// </summary>
    private static readonly HashSet<string> Kinds = ["Dtos", "Domain", "Persistence", "Services", "EventHandlers", "Controllers", "Options"];

    /// <summary>
    /// The folders of slices a feature may hold.
    /// </summary>
    private static readonly HashSet<string> Slices = ["Commands", "Queries"];

    /// <summary>
    /// The folders of a contracts project.
    /// </summary>
    private static readonly HashSet<string> ContractKinds = ["Dtos", "Events", "Queries", "Services"];

    [Fact]
    public void Every_file_declares_the_namespace_of_its_folder()
    {
        var offenders =
            from project in ServerAssemblies.SourceProjects().Concat(TestProjects())
            from file in SourceFiles(project)
            let declared = NamespacePattern().Match(File.ReadAllText(file))
            where declared.Success
            let expected = string.Join('.', [Path.GetFileName(project), .. Folders(project, file)])
            where declared.Groups[1].Value != expected
            select $"{Path.GetRelativePath(project, file)}: {declared.Groups[1].Value} (expected {expected})";

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_module_root_holds_its_module_class_feature_folders_and_its_public_api()
    {
        var offenders =
            from project in ModuleProjects()
            from file in Directory.EnumerateFiles(project, "*.cs")
            where Path.GetFileName(file) != Path.GetFileName(project)["ODC.Modules.".Length..] + "Module.cs"
            select Path.GetRelativePath(project, file);

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_feature_folder_holds_slices_folders_of_one_kind_and_sub_features()
    {
        var offenders = new List<string>();
        foreach (var project in ModuleProjects())
        {
            foreach (var folder in Subfolders(project))
            {
                if (Path.GetFileName(folder) == "PublicApi")
                {
                    offenders.AddRange(Subfolders(folder).Select(f => Path.GetRelativePath(project, f)));
                }
                else
                {
                    CheckFeature(project, folder, offenders);
                }
            }
        }

        Assert.True(offenders.Count == 0, string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void A_contracts_project_groups_its_types_by_kind()
    {
        var offenders =
            from project in ContractProjects()
            from file in SourceFiles(project)
            let folders = Folders(project, file)
            where folders.Count != 1 || !ContractKinds.Contains(folders[0])
            select Path.GetRelativePath(project, file);

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_folder_of_the_kernel_the_platform_or_the_host_holds_files_or_folders_never_both()
    {
        var offenders =
            from project in ServerAssemblies.SourceProjects().Where(static p => !Path.GetFileName(p).StartsWith("ODC.Modules.", StringComparison.Ordinal))
            from folder in AllFolders(project)
            let files = Directory.EnumerateFiles(folder, "*.cs").Select(Path.GetFileName).Where(static f => f is not ("Program.cs" or "DependencyInjection.cs")).ToList()
            where files.Count > 0 && Subfolders(folder).Any(static f => Directory.EnumerateFiles(f, "*.cs", SearchOption.AllDirectories).Any())
            select $"{Path.GetRelativePath(Path.GetDirectoryName(project)!, folder)}: {string.Join(", ", files)}";

        Assert.Empty(offenders);
    }

    [Fact]
    public void A_folder_of_a_test_project_holds_files_or_folders_never_both()
    {
        var offenders =
            from project in TestProjects()
            from folder in AllFolders(project)
            let files = Directory.EnumerateFiles(folder, "*.cs").Select(Path.GetFileName).ToList()
            where files.Count > 0 && (folder == project || Subfolders(folder).Any(static f => Directory.EnumerateFiles(f, "*.cs", SearchOption.AllDirectories).Any()))
            select $"{Path.GetRelativePath(Path.GetDirectoryName(project)!, folder)}: {string.Join(", ", files)}";

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_type_of_a_module_sits_in_the_folder_of_its_kind()
    {
        var offenders =
            from type in ServerAssemblies.Modules.Concat(ServerAssemblies.Contracts).SelectMany(static a => a.GetTypes())
            where !type.IsNested && type.Namespace is not null
            let expected = ExpectedFolder(type)
            where expected is not null && !InFolder(type.Namespace!, expected)
            select $"{type.FullName} belongs in {expected}";

        Assert.Empty(offenders);
    }

    /// <summary>
    /// The folder a module type belongs in by its kind, if its kind decides it.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The folder (Commands|Queries for a slice), or null.</returns>
    private static string? ExpectedFolder(Type type)
    {
        if (type.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>)))
        {
            return "EventHandlers";
        }

        if (type.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>)))
        {
            return "Persistence";
        }

        if (typeof(Entity).IsAssignableFrom(type))
        {
            return "Domain";
        }

        if (typeof(ApiControllerBase).IsAssignableFrom(type))
        {
            return "Controllers";
        }

        if (type.Name.EndsWith("Options", StringComparison.Ordinal) && type.IsClass)
        {
            return "Options";
        }

        if (type.Name.EndsWith("Dto", StringComparison.Ordinal))
        {
            return "Dtos|Commands|Queries";
        }

        return null;
    }

    /// <summary>
    /// Whether a namespace lies in one of the folders (a slice folder: in a use case under it).
    /// </summary>
    /// <param name="ns">The namespace.</param>
    /// <param name="folders">The folders, separated by <c>|</c>.</param>
    /// <returns>True when it does.</returns>
    private static bool InFolder(string ns, string folders)
    {
        var parts = ns.Split('.');
        return folders.Split('|').Any(folder => Slices.Contains(folder)
            ? parts.Length > 1 && parts[^2] == folder
            : parts[^1] == folder);
    }

    /// <summary>
    /// Checks a feature folder and its sub-features.
    /// </summary>
    /// <param name="project">The project folder.</param>
    /// <param name="feature">The feature folder.</param>
    /// <param name="offenders">Collects what is out of place.</param>
    private static void CheckFeature(string project, string feature, List<string> offenders)
    {
        offenders.AddRange(Directory.EnumerateFiles(feature, "*.cs").Select(f => $"loose file {Path.GetRelativePath(project, f)}"));
        foreach (var folder in Subfolders(feature))
        {
            var name = Path.GetFileName(folder);
            if (Slices.Contains(name))
            {
                offenders.AddRange(Directory.EnumerateFiles(folder, "*.cs").Select(f => $"file outside a use case {Path.GetRelativePath(project, f)}"));
                offenders.AddRange(Subfolders(folder).SelectMany(Subfolders).Select(f => $"folder inside a use case {Path.GetRelativePath(project, f)}"));
            }
            else if (Kinds.Contains(name))
            {
                offenders.AddRange(Subfolders(folder).Select(f => $"folder inside {name} {Path.GetRelativePath(project, f)}"));
            }
            else
            {
                CheckFeature(project, folder, offenders);
            }
        }
    }

    /// <summary>
    /// The folders of a file below its project.
    /// </summary>
    /// <param name="project">The project folder.</param>
    /// <param name="file">The file.</param>
    /// <returns>The folder names, outermost first.</returns>
    private static List<string> Folders(string project, string file)
    {
        var relative = Path.GetRelativePath(project, Path.GetDirectoryName(file)!);
        return relative == "." ? [] : [.. relative.Split(Path.DirectorySeparatorChar)];
    }

    /// <summary>
    /// The C# files of a project, without its build output.
    /// </summary>
    /// <param name="project">The project folder.</param>
    /// <returns>The files.</returns>
    private static IEnumerable<string> SourceFiles(string project) =>
        Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(f => Folders(project, f) is not ["bin", ..] and not ["obj", ..]);

    /// <summary>
    /// The folders of a folder, without build output.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The folders.</returns>
    private static IEnumerable<string> Subfolders(string folder) =>
        Directory.EnumerateDirectories(folder).Where(static f => Path.GetFileName(f) is not ("bin" or "obj"));

    /// <summary>
    /// A folder and every folder below it, without build output.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <returns>The folders.</returns>
    private static IEnumerable<string> AllFolders(string folder) => Subfolders(folder).SelectMany(AllFolders).Prepend(folder);

    /// <summary>
    /// The modules' project folders.
    /// </summary>
    /// <returns>The folders.</returns>
    private static IEnumerable<string> ModuleProjects() =>
        ServerAssemblies.SourceProjects().Where(static p => Path.GetFileName(p).StartsWith("ODC.Modules.", StringComparison.Ordinal) && !p.EndsWith(".Contracts", StringComparison.Ordinal));

    /// <summary>
    /// The contracts' project folders.
    /// </summary>
    /// <returns>The folders.</returns>
    private static IEnumerable<string> ContractProjects() =>
        ServerAssemblies.SourceProjects().Where(static p => p.EndsWith(".Contracts", StringComparison.Ordinal));

    /// <summary>
    /// The test projects' folders.
    /// </summary>
    /// <returns>The folders.</returns>
    private static IEnumerable<string> TestProjects() =>
        Directory.EnumerateDirectories(Path.Combine(ServerAssemblies.RepositoryRoot(), "tests"))
            .Where(static p => File.Exists(Path.Combine(p, Path.GetFileName(p) + ".csproj")));

    /// <summary>
    /// The file-scoped namespace declaration of a file.
    /// </summary>
    /// <returns>The pattern.</returns>
    [GeneratedRegex(@"^namespace ([\w.]+);", RegexOptions.Multiline)]
    private static partial Regex NamespacePattern();
}
