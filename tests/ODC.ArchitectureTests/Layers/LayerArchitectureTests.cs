using NetArchTest.Rules;

namespace ODC.ArchitectureTests.Layers;

/// <summary>
/// The layers inside the platform, checked on the compiled code (NetArchTest reads the IL, so a fully qualified name or
/// a <c>global::</c> reference counts as much as a <c>using</c>): <c>Shared</c> knows of the infrastructure only the
/// database contexts; <c>Shared</c> and <c>Infrastructure</c> know nothing of the endpoints. That the platform knows no
/// module and no host is a matter of project references (<see cref="ModuleArchitectureTests"/>). Each exception is
/// listed with its reason, so a new dependency fails until someone decides it is right.
/// </summary>
public sealed class LayerArchitectureTests
{
    /// <summary>
    /// The web layer of the platform: what serves HTTP, built on everything else.
    /// </summary>
    private static readonly string[] WebLayers = ["ODC.Platform.Endpoints"];

    /// <summary>
    /// The types of <c>Shared</c> that know more of the infrastructure than the database contexts, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> SharedOnInfrastructure = new(StringComparer.Ordinal)
    {
        ["ODC.Platform.Shared.Localization.LanguageCultureProvider"] = "reads the language claim of the access token (AppClaimTypes)",
    };

    [Fact]
    public void Shared_knows_of_the_infrastructure_only_the_database_contexts()
    {
        var failing = Failing(Platform().That().ResideInNamespace("ODC.Platform.Shared").ShouldNot().HaveDependencyOnAny(InfrastructureBeyondPersistence()));

        Assert.True(failing.SetEquals(failing.Intersect(SharedOnInfrastructure.Keys)), Explain(failing.Except(SharedOnInfrastructure.Keys), InfrastructureBeyondPersistence()));
    }

    [Fact]
    public void Shared_and_the_infrastructure_know_nothing_of_the_web_layers()
    {
        var failing = Failing(Platform().That().ResideInNamespace("ODC.Platform.Shared").Or().ResideInNamespace("ODC.Platform.Infrastructure").ShouldNot().HaveDependencyOnAny(WebLayers));

        Assert.True(failing.Count == 0, Explain(failing, WebLayers));
    }

    [Fact]
    public void The_exceptions_still_exist()
    {
        var names = ServerAssemblies.Platform.GetTypes().Select(static t => t.FullName).ToHashSet(StringComparer.Ordinal);

        Assert.All(SharedOnInfrastructure.Keys, name => Assert.Contains(name, names));
    }

    /// <summary>
    /// The types of the platform.
    /// </summary>
    /// <returns>The types.</returns>
    private static Types Platform() => Types.InAssembly(ServerAssemblies.Platform);

    /// <summary>
    /// The infrastructure's namespaces and root types other than the database contexts (<c>Persistence.Contexts</c>).
    /// </summary>
    /// <returns>The names (a dependency on a namespace counts its sub-namespaces).</returns>
    private static string[] InfrastructureBeyondPersistence()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var type in ServerAssemblies.Platform.GetTypes().Where(static t => !t.IsNested && t.Namespace?.StartsWith("ODC.Platform.Infrastructure", StringComparison.Ordinal) == true))
        {
            var space = type.Namespace!;
            if (space == "ODC.Platform.Infrastructure")
            {
                names.Add(type.FullName!);
            }
            else if (space != "ODC.Platform.Infrastructure.Persistence.Contexts")
            {
                // The second level (Identity, Email, …), or the third under Persistence (Interceptors, Seeding, Configurations).
                var depth = space.StartsWith("ODC.Platform.Infrastructure.Persistence.", StringComparison.Ordinal) ? 5 : 4;
                names.Add(string.Join('.', space.Split('.').Take(depth)));
            }
        }

        return [.. names];
    }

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
            var used = forbidden.Where(name => !Platform().That().ResideInNamespace(type[..dot]).And().HaveName(type[(dot + 1)..]).ShouldNot().HaveDependencyOn(name).GetResult().IsSuccessful);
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
