using System.Reflection;
using NetArchTest.Rules;
using ODC.Web.Endpoints;
using ODC.Web.Modules;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The layers of the server, checked on the compiled code (NetArchTest reads the IL, so a fully qualified name or a
/// <c>global::</c> reference counts as much as a <c>using</c>): the platform (<c>Shared</c>, <c>Infrastructure</c>,
/// <c>Messaging</c>, <c>Endpoints</c>, <c>Security</c>) knows no module — the modules bring their data, services, seeds and
/// endpoints through <c>IModule</c>, and only the host (<c>Hosting</c>, <c>Realtime</c>, <c>Program</c>) puts them
/// together; <c>Shared</c> knows of the infrastructure only the database contexts; <c>Shared</c> and
/// <c>Infrastructure</c> know nothing of the web layers (endpoints, hosting, the hub). Each exception is listed with its
/// reason, so a new dependency fails until someone decides it is right.
/// </summary>
public sealed class LayerArchitectureTests
{
    /// <summary>
    /// The application's assembly.
    /// </summary>
    private static readonly Assembly App = typeof(IEndpoint).Assembly;

    /// <summary>
    /// The web layers: what serves HTTP and the hub, built on everything else.
    /// </summary>
    private static readonly string[] WebLayers = ["ODC.Web.Endpoints", "ODC.Web.Hosting", "ODC.Web.Realtime"];

    /// <summary>
    /// The platform's namespaces.
    /// </summary>
    private static readonly string[] Platform = ["ODC.Web.Shared", "ODC.Web.Infrastructure", "ODC.Web.Messaging", "ODC.Web.Endpoints", "ODC.Web.Security"];

    /// <summary>
    /// The types of the platform that know a module, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> PlatformOnModules = new(StringComparer.Ordinal)
    {
    };

    /// <summary>
    /// The types of <c>Shared</c> that know more of the infrastructure than the database contexts, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> SharedOnInfrastructure = new(StringComparer.Ordinal)
    {
        ["ODC.Web.Shared.Localization.LanguageCultureProvider"] = "reads the language claim of the access token (AppClaimTypes)",
    };

    [Fact]
    public void The_platform_knows_no_module()
    {
        var modules = ModuleNamespaces();
        var failing = Failing(InPlatform().ShouldNot().HaveDependencyOnAny(modules));

        Assert.True(failing.SetEquals(failing.Intersect(PlatformOnModules.Keys)), Explain(failing.Except(PlatformOnModules.Keys), modules));
    }

    [Fact]
    public void Every_module_is_found()
    {
        Assert.Equal(["Communication", "Documents", "Identity", "Notifications", "Organizations", "People"], ModuleNamespaces().Select(static n => n.Split('.')[^1]).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Shared_knows_of_the_infrastructure_only_the_database_contexts()
    {
        var failing = Failing(Types.InAssembly(App).That().ResideInNamespace("ODC.Web.Shared").ShouldNot().HaveDependencyOnAny(InfrastructureBeyondPersistence()));

        Assert.True(failing.SetEquals(failing.Intersect(SharedOnInfrastructure.Keys)), Explain(failing.Except(SharedOnInfrastructure.Keys), InfrastructureBeyondPersistence()));
    }

    [Fact]
    public void Shared_and_the_infrastructure_know_nothing_of_the_web_layers()
    {
        var failing = Failing(Types.InAssembly(App).That().ResideInNamespace("ODC.Web.Shared").Or().ResideInNamespace("ODC.Web.Infrastructure").ShouldNot().HaveDependencyOnAny(WebLayers));

        Assert.True(failing.Count == 0, Explain(failing, WebLayers));
    }

    [Fact]
    public void The_exceptions_still_exist()
    {
        var names = App.GetTypes().Select(static t => t.FullName).ToHashSet(StringComparer.Ordinal);

        Assert.All(PlatformOnModules.Keys.Concat(SharedOnInfrastructure.Keys), name => Assert.Contains(name, names));
    }

    /// <summary>
    /// The infrastructure's namespaces and root types other than the database contexts (<c>Persistence</c>).
    /// </summary>
    /// <returns>The names (a dependency on a namespace counts its sub-namespaces).</returns>
    private static string[] InfrastructureBeyondPersistence()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in App.GetTypes().Where(static t => !t.IsNested && t.Namespace?.StartsWith("ODC.Web.Infrastructure", StringComparison.Ordinal) == true))
        {
            var space = type.Namespace!;
            if (space == "ODC.Web.Infrastructure")
            {
                names.Add(type.FullName!);
            }
            else if (space != "ODC.Web.Infrastructure.Persistence")
            {
                // The second level (Identity, Email, …), or the third under Persistence (Seeding, Migrations).
                var depth = space.StartsWith("ODC.Web.Infrastructure.Persistence.", StringComparison.Ordinal) ? 5 : 4;
                names.Add(string.Join('.', space.Split('.').Take(depth)));
            }
        }

        return [.. names];
    }

    /// <summary>
    /// The types of the platform.
    /// </summary>
    /// <returns>The predicate list.</returns>
    private static PredicateList InPlatform()
    {
        var types = Types.InAssembly(App).That().ResideInNamespace(Platform[0]);
        foreach (var space in Platform.Skip(1))
        {
            types = types.Or().ResideInNamespace(space);
        }

        return types;
    }

    /// <summary>
    /// The namespace of every module (<c>ODC.Web.Modules.&lt;Name&gt;</c>, a dependency counts its sub-namespaces); the
    /// root <c>ODC.Web.Modules</c> holds the platform's abstractions of a module (<c>IModule</c>, <c>IModuleSeed</c>).
    /// </summary>
    /// <returns>The namespaces.</returns>
    private static string[] ModuleNamespaces()
        => [.. ModuleCatalog.All.Select(static m => m.GetType().Namespace!).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// Names what each type that breaks a rule depends on.
    /// </summary>
    /// <param name="types">The types.</param>
    /// <param name="forbidden">The forbidden namespaces and types.</param>
    /// <returns>The explanation.</returns>
    private static string Explain(IEnumerable<string> types, string[] forbidden)
    {
        var lines = types.Select(type =>
        {
            var dot = type.LastIndexOf('.');
            var used = forbidden.Where(name => !Types.InAssembly(App).That().ResideInNamespace(type[..dot]).And().HaveName(type[(dot + 1)..]).ShouldNot().HaveDependencyOn(name).GetResult().IsSuccessful);
            return $"{type} → {string.Join(", ", used)}";
        });
        return "Not allowed (fix it, or list it with the reason):" + Environment.NewLine + string.Join(Environment.NewLine, lines);
    }

    /// <summary>
    /// The types that break a rule, by their outer type (a lambda's closure counts as its type).
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The full names.</returns>
    private static HashSet<string> Failing(ConditionList rule)
    {
        var failing = rule.GetResult().FailingTypeNames ?? [];
        return [.. failing.Select(static n => n.Split('+', '/')[0])];
    }
}
