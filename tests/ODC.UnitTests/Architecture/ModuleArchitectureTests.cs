using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using ODC.Web.Endpoints;
using ODC.Web.Messaging;
using ODC.Web.Modules;
using ODC.Web.Security;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The rules of the modules and their slices, checked on the sources and the compiled assembly (our own tests, no
/// library): a module reaches another only through its contracts (<c>ODC.Web.Modules.&lt;Name&gt;.Contracts</c>),
/// nobody injects another module's internals, every module is registered, handlers and endpoints stay internal and
/// registered, the domain knows nothing of persistence or HTTP.
/// </summary>
public sealed partial class ModuleArchitectureTests
{
    /// <summary>
    /// The places where a module still uses another module's insides, with the reason. Every entry is a debt of the
    /// modular monolith plan (stage 2: reads through contracts): the list only shrinks, and an entry the code no longer
    /// needs fails <see cref="Every_debt_is_still_needed"/>.
    /// </summary>
    private static readonly Dictionary<(string Module, string Uses), string> Debts = new()
    {
        [("Documents", "Communication.News")] = "the home page shows the latest news through the news list query (contract ILatestNews)",
        [("Notifications", "Documents.Domain")] = "the reaction reads the document, its status and signers for the notification (contract IDocumentFacts)",
        [("Notifications", "Communication.Tickets.Domain")] = "the reactions read the request and its counterparts (contract ITicketFacts)",
    };

    /// <summary>
    /// The assembly of the application.
    /// </summary>
    private static readonly Assembly App = typeof(IEndpoint).Assembly;

    [Fact]
    public void Modules_use_each_other_only_through_their_contracts()
    {
        var violations = CrossModuleReferences()
            .Where(static r => !Debts.ContainsKey((r.Module, r.Uses)))
            .Select(static r => $"{r.File} uses ODC.Web.Modules.{r.Uses}")
            .Distinct()
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Every_debt_is_still_needed()
    {
        var used = CrossModuleReferences().Select(static r => (r.Module, r.Uses)).ToHashSet();

        Assert.Empty(Debts.Keys.Where(d => !used.Contains(d)).Select(static d => $"{d.Module} → {d.Uses}"));
    }

    [Fact]
    public void Every_module_folder_is_a_registered_module()
    {
        var folders = Directory.EnumerateDirectories(ModulesFolder()).Select(Path.GetFileName).Order(StringComparer.Ordinal);
        var registered = ApplicationModules.All.Select(static m => m.Name).Order(StringComparer.Ordinal);

        Assert.Equal(folders, registered);
        Assert.All(ApplicationModules.All, static m => Assert.Equal($"ODC.Web.Modules.{m.Name}", m.GetType().Namespace));
    }

    [Fact]
    public void Contracts_expose_nothing_of_a_module()
    {
        var violations =
            from type in App.GetTypes()
            let module = ModuleOf(type)
            where module is not null && type.Namespace!.Split('.').Contains("Contracts")
            from used in UsedTypes(type)
            let other = ModuleOf(used)
            where other is not null && !used.Namespace!.Split('.').Contains("Contracts")
            select $"{type.FullName} uses {used.FullName}";

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void No_type_takes_the_internal_types_of_another_module()
    {
        var violations =
            from type in App.GetTypes()
            let module = ModuleOf(type)
            where module is not null
            from constructor in type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            from parameter in constructor.GetParameters()
            let dependency = parameter.ParameterType
            let other = ModuleOf(dependency)
            where other is not null && other != module && !dependency.IsVisible
            select $"{type.FullName} takes {dependency.FullName}";

        Assert.Empty(violations.Distinct());
    }

    [Fact]
    public void Handlers_endpoints_and_reactions_are_internal_and_sealed()
    {
        var violations =
            from type in App.GetTypes()
            where ModuleOf(type) is not null
                  && (typeof(IEndpoint).IsAssignableFrom(type)
                      || type.GetInterfaces().Any(static i => i.IsGenericType && (i.GetGenericTypeDefinition() == typeof(IRequestHandler<,>) || i.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>))))
                  && (type.IsVisible || !type.IsSealed)
            select type.FullName;

        Assert.Empty(violations);
    }

    [Fact]
    public void Every_request_names_its_permission_or_says_why_it_needs_none()
    {
        var unmarked = App.GetTypes()
            .Where(static t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .Where(static t => t.GetCustomAttribute<RequirePermissionAttribute>() is null && t.GetCustomAttribute<NoPermissionAttribute>() is null)
            .Select(static t => t.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(unmarked.Count == 0, "Requests without [RequirePermission] or [NoPermission]: " + string.Join(", ", unmarked));
    }

    [Fact]
    public void Every_request_has_exactly_one_handler_and_it_is_registered_with_the_pipeline()
    {
        var handlers = MessagingServiceCollectionExtensions.FindHandlers(App).ToList();
        var duplicates = handlers.GroupBy(static h => h.Contract).Where(static g => g.Count() > 1).Select(static g => g.Key.ToString());
        Assert.Empty(duplicates);

        var requests = App.GetTypes()
            .Where(static t => t is { IsClass: true, IsAbstract: false } && t.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequest<>)))
            .Where(static t => !t.IsNested || t.DeclaringType?.Namespace?.StartsWith("ODC.Web.Modules", StringComparison.Ordinal) == true);
        var handled = handlers.Select(static h => h.Contract.GetGenericArguments()[0]).ToHashSet();
        Assert.Empty(requests.Where(r => !handled.Contains(r)).Select(static r => r.FullName));

        var services = new ServiceCollection().AddApplication();
        var registered = services.Where(static d => d.ImplementationFactory is not null).Select(static d => d.ServiceType).ToHashSet();
        Assert.Empty(handlers.Where(h => !registered.Contains(h.Contract)).Select(static h => h.Handler.FullName));
    }

    [Fact]
    public void The_domain_knows_nothing_of_persistence_http_or_the_pipeline()
    {
        string[] forbidden = ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "ODC.Web.Infrastructure", "ODC.Web.Endpoints", "ODC.Web.Messaging", "ODC.Web.Modules"];
        var root = Path.Combine(RepositoryRoot(), "src", "ODC.Web");
        var violations =
            from file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            let relative = Path.GetRelativePath(root, file)
            where relative.Split(Path.DirectorySeparatorChar).Contains("Domain") && !relative.StartsWith("bin", StringComparison.Ordinal) && !relative.StartsWith("obj", StringComparison.Ordinal)
            let ownModule = relative.StartsWith("Modules", StringComparison.Ordinal) ? "ODC.Web.Modules." + relative.Split(Path.DirectorySeparatorChar)[1] + "." : null
            from line in File.ReadLines(file)
            where line.StartsWith("using ", StringComparison.Ordinal)
            let ns = line["using ".Length..].TrimEnd(';')
            where forbidden.Any(f => ns.StartsWith(f, StringComparison.Ordinal))
                  && (ownModule is null || !(ns + ".").StartsWith(ownModule, StringComparison.Ordinal))
                  && !ns.Split('.').Contains("Contracts")
            select $"{relative}: {line}";

        Assert.Empty(violations);
    }

    /// <summary>
    /// Finds every reference of a module's source to another module (a using directive or a qualified name), with the
    /// namespace it names below <c>ODC.Web.Modules</c>; references to another module's contracts are left out.
    /// </summary>
    /// <returns>The references.</returns>
    private static IEnumerable<(string File, string Module, string Uses)> CrossModuleReferences()
    {
        var namespaces = App.GetTypes().Select(static t => t.Namespace).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach (var file in Directory.EnumerateFiles(ModulesFolder(), "*.cs", SearchOption.AllDirectories))
        {
            var parts = Path.GetRelativePath(ModulesFolder(), file).Split(Path.DirectorySeparatorChar);
            if (parts.Length < 2)
            {
                continue;
            }

            var module = parts[0];
            foreach (Match match in ModuleReference().Matches(File.ReadAllText(file)))
            {
                var target = NamespaceOf(match.Groups["name"].Value, namespaces);
                var segments = target.Split('.');
                if (target.Length > 0 && segments[0] != module && !segments.Contains("Contracts"))
                {
                    yield return (Path.GetRelativePath(ModulesFolder(), file), module, target);
                }
            }
        }
    }

    /// <summary>
    /// Finds the module of a type: the namespace segment after <c>ODC.Web.Modules</c>.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The module, or <see langword="null"/> outside the modules.</returns>
    private static string? ModuleOf(Type type)
    {
        var parts = (type.Namespace ?? string.Empty).Split('.');
        return parts is ["ODC", "Web", "Modules", var module, ..] ? module : null;
    }

    /// <summary>
    /// Lists the types a type's public surface uses: its base type, interfaces, and the types of its public members.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The used types (generic arguments unwrapped).</returns>
    private static IEnumerable<Type> UsedTypes(Type type)
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var direct = new List<Type?> { type.BaseType };
        direct.AddRange(type.GetInterfaces());
        direct.AddRange(type.GetProperties(Public).Select(static p => p.PropertyType));
        direct.AddRange(type.GetFields(Public).Select(static f => f.FieldType));
        foreach (var method in type.GetMethods(Public).Where(static m => !m.IsSpecialName))
        {
            direct.Add(method.ReturnType);
            direct.AddRange(method.GetParameters().Select(static p => p.ParameterType));
        }

        foreach (var constructor in type.GetConstructors())
        {
            direct.AddRange(constructor.GetParameters().Select(static p => p.ParameterType));
        }

        return direct.OfType<Type>().SelectMany(Unwrap);
    }

    /// <summary>
    /// Unwraps arrays, references and generic arguments into the types they name.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The type and the types inside it.</returns>
    private static IEnumerable<Type> Unwrap(Type type)
    {
        if (type.HasElementType)
        {
            return Unwrap(type.GetElementType()!);
        }

        return type.IsGenericType ? type.GetGenericArguments().SelectMany(Unwrap).Prepend(type) : [type];
    }

    /// <summary>
    /// Finds the namespace part of a qualified name below <c>ODC.Web.Modules</c> (a using directive names a namespace,
    /// a qualified name in code ends with a type and maybe a member).
    /// </summary>
    /// <param name="name">The name after <c>ODC.Web.Modules.</c>.</param>
    /// <param name="namespaces">The namespaces of the application.</param>
    /// <returns>The namespace without the prefix, or an empty string.</returns>
    private static string NamespaceOf(string name, HashSet<string> namespaces)
    {
        var parts = name.Split('.');
        for (var length = parts.Length; length > 0; length--)
        {
            var candidate = string.Join('.', parts[..length]);
            if (namespaces.Contains("ODC.Web.Modules." + candidate))
            {
                return candidate;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Finds the repository root (the folder with the solution file).
    /// </summary>
    /// <returns>The path.</returns>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "OrganizationalDocumentsCabinet.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository root was not found.");
    }

    /// <summary>
    /// Gets the folder of the modules.
    /// </summary>
    /// <returns>The path.</returns>
    private static string ModulesFolder() => Path.Combine(RepositoryRoot(), "src", "ODC.Web", "Modules");

    /// <summary>
    /// A reference to a module namespace (a using directive or a qualified name).
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex(@"\bODC\.Web\.Modules\.(?<name>\w+(?:\.\w+)*)")]
    private static partial Regex ModuleReference();
}
