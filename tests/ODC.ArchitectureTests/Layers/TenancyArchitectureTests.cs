using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.Extensions.DependencyInjection;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The rules that keep an organization's data in its own database: an organization's database is opened only through the
/// organization of the unit of work (never built by hand), the organization of a unit of work is chosen only by the
/// request pipeline or the server's own scopes, the private folder is reached only through the storages, and only the
/// platform's infrastructure knows the databases' credentials. The compiler enforces them
/// (Microsoft.CodeAnalysis.BannedApiAnalyzers, <c>src/BannedSymbols.txt</c> and <c>src/BannedSymbols.Outside.txt</c>; a
/// place that may break one says why in a <c>#pragma warning disable RS0030</c>), so these tests only check that the
/// lists are in force: every project reads them, every entry is the documentation comment ID of a symbol that exists (an
/// entry that names nothing bans nothing) and every overload of a banned member is banned too (review R7-Q02).
/// </summary>
public sealed class TenancyArchitectureTests
{
    /// <summary>
    /// The lists in <c>src</c>, with the projects that must read each one.
    /// </summary>
    private static readonly (string File, string[] Readers)[] Lists =
    [
        ("BannedSymbols.txt", ["ODC.Server.props", Path.Combine("ODC.Web", "ODC.Web.csproj")]),
        ("BannedSymbols.Outside.txt", ["ODC.Server.props", Path.Combine("ODC.Web", "ODC.Web.csproj")]),
    ];

    [Fact]
    public void The_server_projects_read_the_lists_of_banned_symbols()
    {
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");

        foreach (var (file, readers) in Lists)
        {
            Assert.True(File.Exists(Path.Combine(src, file)), file);
            foreach (var reader in readers)
            {
                Assert.Contains($"{file}\"", File.ReadAllText(Path.Combine(src, reader)), StringComparison.Ordinal);
            }
        }

        // The platform's own infrastructure is the one place that knows the connections and secrets, so only it skips the
        // second list; the modules take it through the shared props file.
        Assert.Contains("'$(MSBuildProjectName)' != 'ODC.Platform'", File.ReadAllText(Path.Combine(src, "ODC.Server.props")), StringComparison.Ordinal);
        foreach (var project in ServerAssemblies.SourceProjects().Where(static p => Path.GetFileName(p).StartsWith("ODC.Modules.", StringComparison.Ordinal) && !Path.GetFileName(p).EndsWith(".Contracts", StringComparison.Ordinal)))
        {
            Assert.Contains("ODC.Server.props", File.ReadAllText(Directory.EnumerateFiles(project, "*.csproj").Single()), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Every_banned_symbol_names_something_that_exists_and_every_overload_of_a_banned_member_is_banned()
    {
        // Review R7-Q02: the analyzer matches the whole documentation ID, parameters included, so an entry must be the
        // ID of a member that exists (not only its name), and a new overload — another constructor of
        // OrganizationDbContext — must be listed too, or it would open what the entry closes.
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");
        var assemblies = ServerAssemblies.All.Append(typeof(Npgsql.NpgsqlConnection).Assembly).Append(typeof(ServiceCollectionHostedServiceExtensions).Assembly).ToList();
        var entries = Lists
            .SelectMany(list => File.ReadAllLines(Path.Combine(src, list.File)))
            .Where(static line => line.Length > 1 && line[1] == ':')
            .Select(static line => line.Split(';')[0])
            .ToList();

        Assert.NotEmpty(entries);
        Assert.Contains(entries, static entry => entry.StartsWith("M:ODC.Platform.Infrastructure.Persistence.Contexts.OrganizationDbContext.#ctor(", StringComparison.Ordinal));
        var problems = Unbanned(entries, assemblies);

        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void The_check_finds_an_entry_that_names_no_overload_and_an_overload_nobody_banned()
    {
        // The check of the test above on a type of its own: an entry with parameters no overload has names nothing, and
        // every overload of a listed member that the list leaves out is reported — generic ones in the compiler's form.
        Assert.Equal("1", new Overloaded(1).Value);
        const string Type = "ODC.ArchitectureTests.Layers.TenancyArchitectureTests.Overloaded";
        List<string> entries = [$"M:{Type}.#ctor(System.String)", $"M:{Type}.Open(System.Int32)", $"M:{Type}.Open(System.Int64)", $"P:{Type}.Value"];

        var problems = Unbanned(entries, [typeof(TenancyArchitectureTests).Assembly]);

        Assert.Equal(
            [
                $"M:{Type}.#ctor(System.Int32) — an overload of a banned member that is not banned itself",
                $"M:{Type}.Open(System.Collections.Generic.IReadOnlyList{{System.Guid}}) — an overload of a banned member that is not banned itself",
                $"M:{Type}.Open(System.Int64) — names nothing",
                $"M:{Type}.Open``1(System.Collections.Generic.IEnumerable{{``0}},``0[]) — an overload of a banned member that is not banned itself",
            ],
            problems.Select(static problem => problem.Split(" (", 2)[0]).Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// What a list of banned symbols leaves open: an entry that is no documentation comment ID of an existing type or
    /// member, and every overload (constructor, method or indexer of the same name, not private) of a banned member that
    /// the list does not name (review R7-Q02).
    /// </summary>
    /// <param name="entries">The IDs of the list (<c>T:</c>, <c>M:</c> or <c>P:</c>).</param>
    /// <param name="assemblies">The assemblies to look in.</param>
    /// <returns>The problems, one line each.</returns>
    private static List<string> Unbanned(IReadOnlyCollection<string> entries, IReadOnlyCollection<Assembly> assemblies)
    {
        var problems = new List<string>();
        foreach (var entry in entries)
        {
            if (entry[0] == 'T')
            {
                if (FindType(entry[2..], assemblies) is null)
                {
                    problems.Add($"{entry} — names nothing");
                }

                continue;
            }

            var open = entry.IndexOf('(', StringComparison.Ordinal);
            var name = open < 0 ? entry[2..] : entry[2..open];
            var dot = name.LastIndexOf('.');
            var member = name[(dot + 1)..];
            var arity = member.IndexOf("``", StringComparison.Ordinal);
            if (arity >= 0)
            {
                member = member[..arity];
            }

            if (FindType(name[..dot], assemblies) is not { } type)
            {
                problems.Add($"{entry} — names nothing (no type {name[..dot]})");
                continue;
            }

            var overloads = Overloads(type, member == "#ctor" ? ConstructorInfo.ConstructorName : member).Select(IdOf).ToList();
            if (!overloads.Contains(entry, StringComparer.Ordinal))
            {
                problems.Add($"{entry} — names nothing (the members of that name: {string.Join(", ", overloads)})");
            }

            problems.AddRange(overloads.Where(id => !entries.Contains(id, StringComparer.Ordinal)).Select(static id => $"{id} — an overload of a banned member that is not banned itself"));
        }

        return [.. problems.Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds a type by the name a documentation comment ID gives it (nested types are separated by a dot there).
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="assemblies">The assemblies to look in.</param>
    /// <returns>The type, or <see langword="null"/>.</returns>
    private static Type? FindType(string name, IReadOnlyCollection<Assembly> assemblies)
    {
        var candidate = name;
        while (true)
        {
            if (assemblies.Select(a => a.GetType(candidate)).OfType<Type>().FirstOrDefault() is { } type)
            {
                return type;
            }

            var dot = candidate.LastIndexOf('.');
            if (dot < 0)
            {
                return null;
            }

            candidate = candidate[..dot] + "+" + candidate[(dot + 1)..];
        }
    }

    /// <summary>
    /// The members of a type that the banned list must name together: the constructors, or the methods and properties of
    /// one name, declared by the type itself and not private (a private one is reached only by the type itself).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="name">The member's name (<c>.ctor</c> for the constructors).</param>
    /// <returns>The members.</returns>
    private static IEnumerable<MemberInfo> Overloads(Type type, string name)
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        IEnumerable<MemberInfo> members = name == ConstructorInfo.ConstructorName
            ? type.GetConstructors(Declared)
            : type.GetMember(name, MemberTypes.Method | MemberTypes.Property, Declared);
        return members.Where(static member => member switch
        {
            MethodBase method => !method.IsPrivate,
            PropertyInfo property => !(property.GetMethod?.IsPrivate ?? true) || !(property.SetMethod?.IsPrivate ?? true),
            _ => true,
        });
    }

    /// <summary>
    /// The documentation comment ID of a constructor, method or property, as the compiler writes it (ECMA-334 annex D).
    /// </summary>
    /// <param name="member">The member.</param>
    /// <returns>The ID.</returns>
    private static string IdOf(MemberInfo member) => member switch
    {
        ConstructorInfo constructor => $"M:{TypeName(constructor.DeclaringType!)}.#ctor{Parameters(constructor.GetParameters())}",
        MethodInfo method => $"M:{TypeName(method.DeclaringType!)}.{method.Name}{(method.IsGenericMethodDefinition ? "``" + method.GetGenericArguments().Length.ToString(CultureInfo.InvariantCulture) : string.Empty)}{Parameters(method.GetParameters())}{(method.Name is "op_Implicit" or "op_Explicit" ? "~" + ParameterType(method.ReturnType) : string.Empty)}",
        PropertyInfo property => $"P:{TypeName(property.DeclaringType!)}.{property.Name}{Parameters(property.GetIndexParameters())}",
        _ => throw new ArgumentException($"No ID for {member.MemberType}.", nameof(member)),
    };

    /// <summary>
    /// The parameter list of an ID: nothing without parameters, else the types in parentheses.
    /// </summary>
    /// <param name="parameters">The parameters.</param>
    /// <returns>The list.</returns>
    private static string Parameters(ParameterInfo[] parameters)
        => parameters.Length == 0 ? string.Empty : "(" + string.Join(',', parameters.Select(static p => ParameterType(p.ParameterType))) + ")";

    /// <summary>
    /// The name of a type declaring a member in an ID: its full name, nested types separated by a dot (a generic
    /// definition keeps its arity, <c>List`1</c>).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The name.</returns>
    private static string TypeName(Type type) => (type.FullName ?? type.Name).Replace('+', '.');

    /// <summary>
    /// The type of a parameter in an ID: type arguments in braces, the generic parameters of a type as <c>`n</c> and of
    /// a method as <c>``n</c>, arrays, pointers and references as the compiler writes them.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>Its form in an ID.</returns>
    private static string ParameterType(Type type)
    {
        if (type.IsByRef)
        {
            return ParameterType(type.GetElementType()!) + "@";
        }

        if (type.IsPointer)
        {
            return ParameterType(type.GetElementType()!) + "*";
        }

        if (type.IsArray)
        {
            var rank = type.GetArrayRank();
            return ParameterType(type.GetElementType()!) + (type.IsSZArray ? "[]" : "[" + string.Join(',', Enumerable.Repeat("0:", rank)) + "]");
        }

        if (type.IsGenericParameter)
        {
            return (type.DeclaringMethod is null ? "`" : "``") + type.GenericParameterPosition.ToString(CultureInfo.InvariantCulture);
        }

        if (!type.IsGenericType)
        {
            return TypeName(type);
        }

        // The definition's name without its arity, then the arguments: System.Collections.Generic.List{System.Int32}.
        var name = new StringBuilder();
        var skipping = false;
        foreach (var character in TypeName(type.GetGenericTypeDefinition()))
        {
            skipping = character == '`' || (skipping && char.IsAsciiDigit(character));
            if (!skipping)
            {
                name.Append(character);
            }
        }

        return $"{name}{{{string.Join(',', type.GetGenericArguments().Select(ParameterType))}}}";
    }

    /// <summary>
    /// A type with overloads for the check of the check: two constructors and three methods of one name.
    /// </summary>
    private sealed class Overloaded
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="Overloaded"/> class from a text.
        /// </summary>
        /// <param name="value">The value.</param>
        public Overloaded(string value) => Value = value;

        /// <summary>
        /// Initializes a new instance of the <see cref="Overloaded"/> class from a number.
        /// </summary>
        /// <param name="value">The value.</param>
        public Overloaded(int value) => Value = value.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Gets the value.
        /// </summary>
        public string Value { get; }

        /// <summary>
        /// An overload with a number.
        /// </summary>
        /// <param name="count">A number.</param>
        /// <returns>The value with it.</returns>
        public string Open(int count) => Value + count.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// An overload with a list.
        /// </summary>
        /// <param name="ids">A list.</param>
        /// <returns>The value with its length.</returns>
        public string Open(IReadOnlyList<Guid> ids) => Value + ids.Count.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// A generic overload.
        /// </summary>
        /// <typeparam name="T">The items' type.</typeparam>
        /// <param name="items">Some items.</param>
        /// <param name="more">More items.</param>
        /// <returns>The value with their number.</returns>
        public string Open<T>(IEnumerable<T> items, T[] more) => Value + (items.Count() + more.Length).ToString(CultureInfo.InvariantCulture);
    }
}
