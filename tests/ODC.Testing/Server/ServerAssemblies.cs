using System.Reflection;
using ODC.Channels.Core.Telegram;
using ODC.Platform.Endpoints;
using ODC.Processing.Core.Images;
using ODC.SharedKernel.Domain;
using ODC.Web.Composition;

namespace ODC.Testing.Server;

/// <summary>
/// The assemblies of the server (docs/ARCHITECTURE.md): the shared kernel, the leaf libraries that speak to
/// messengers and parse files, the platform, every module with its contracts and the host. Tests that scan the compiled code scan all of them, so a rule holds wherever the code moves.
/// </summary>
internal static class ServerAssemblies
{
    /// <summary>
    /// Gets the shared kernel (<c>ODC.SharedKernel</c>).
    /// </summary>
    public static Assembly Kernel => typeof(Entity).Assembly;

    /// <summary>
    /// Gets the leaf library the notification gateway shares with the cabinet (<c>ODC.Channels.Core</c>).
    /// </summary>
    public static Assembly ChannelsCore => typeof(TelegramApi).Assembly;

    /// <summary>
    /// Gets the leaf library the processing service shares with the cabinet (<c>ODC.Processing.Core</c>).
    /// </summary>
    public static Assembly ProcessingCore => typeof(ImageEncoder).Assembly;

    /// <summary>
    /// Gets the platform (<c>ODC.Platform</c>).
    /// </summary>
    public static Assembly Platform => typeof(IEndpoint).Assembly;

    /// <summary>
    /// Gets the host (<c>ODC.Web</c>).
    /// </summary>
    public static Assembly Host => typeof(ApplicationModules).Assembly;

    /// <summary>
    /// Gets the modules' assemblies (<c>ODC.Modules.&lt;Name&gt;</c>), in the order of the host.
    /// </summary>
    public static IReadOnlyList<Assembly> Modules => field ??= [.. ApplicationModules.All.Select(static m => m.GetType().Assembly)];

    /// <summary>
    /// Gets the modules' contracts (<c>ODC.Modules.&lt;Name&gt;.Contracts</c>), in the order of the host.
    /// </summary>
    public static IReadOnlyList<Assembly> Contracts => field ??= [.. ApplicationModules.All.Select(static m => Assembly.Load($"ODC.Modules.{m.Name}.Contracts"))];

    /// <summary>
    /// Gets every assembly of the server.
    /// </summary>
    public static IReadOnlyList<Assembly> All => field ??= [Kernel, ChannelsCore, ProcessingCore, Platform, .. Contracts, .. Modules, Host];

    /// <summary>
    /// Lists every type of the server.
    /// </summary>
    /// <returns>The types.</returns>
    public static IEnumerable<Type> Types() => All.SelectMany(static a => a.GetTypes());

    /// <summary>
    /// Lists the endpoints of the modules: a class per address, in the folder of its use case.
    /// </summary>
    /// <returns>The classes.</returns>
    public static IEnumerable<Type> Endpoints() => Types().Where(static type => typeof(IEndpoint).IsAssignableFrom(type) && !type.IsInterface);

    /// <summary>
    /// Finds the module of a type: the namespace segment after <c>ODC.Modules</c> (a module's contracts belong to it).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The module, or <see langword="null"/> outside the modules.</returns>
    public static string? ModuleOf(Type type)
        => (type.Namespace ?? string.Empty).Split('.') is ["ODC", "Modules", var module, ..] ? module : null;

    /// <summary>
    /// Finds the repository root (the folder with the solution file).
    /// </summary>
    /// <returns>The path.</returns>
    public static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OrganizationalDocumentsCabinet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    /// <summary>
    /// Lists the source folders of the server's projects (the kernel, the leaf libraries, the platform, every module and contracts project,
    /// the host).
    /// </summary>
    /// <returns>The paths.</returns>
    public static IReadOnlyList<string> SourceProjects()
    {
        var src = Path.Combine(RepositoryRoot(), "src");
        return
        [
            Path.Combine(src, "ODC.SharedKernel"),
            Path.Combine(src, "ODC.Channels.Core"),
            Path.Combine(src, "ODC.Processing.Core"),
            Path.Combine(src, "ODC.Platform"),
            .. Directory.EnumerateDirectories(Path.Combine(src, "Modules")).Order(StringComparer.Ordinal),
            Path.Combine(src, "ODC.Web"),
        ];
    }

    /// <summary>
    /// Lists the folders of the test projects: those of <c>tests/</c> and of <c>tests/Modules/</c>, the shared support
    /// (<c>ODC.Testing</c>) among them.
    /// </summary>
    /// <returns>The folders.</returns>
    public static IReadOnlyList<string> TestProjects()
    {
        var tests = Path.Combine(RepositoryRoot(), "tests");
        return
        [
            .. Directory.EnumerateDirectories(tests)
                .Concat(Directory.EnumerateDirectories(Path.Combine(tests, "Modules")))
                .Where(static p => File.Exists(Path.Combine(p, Path.GetFileName(p) + ".csproj")))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>
    /// Lists the C# sources of a project folder, without <c>bin</c> and <c>obj</c>.
    /// </summary>
    /// <param name="project">The project folder.</param>
    /// <returns>The files.</returns>
    public static IEnumerable<string> SourceFiles(string project)
        => Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(file => Path.GetRelativePath(project, file).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"));
}
