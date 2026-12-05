using System.Reflection;
using NetArchTest.Rules;
using ODC.Web.Endpoints;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The layers of the server, checked on the compiled code (NetArchTest reads the IL, so a fully qualified name or a
/// <c>global::</c> reference counts as much as a <c>using</c>): <c>Shared</c> is the kernel every feature builds on and
/// knows no feature and of the infrastructure only the database contexts; <c>Shared</c> and <c>Infrastructure</c> know
/// nothing of the web layers (endpoints, hosting, the hub); <c>Infrastructure</c> knows the features' entities, not their
/// slices. Each exception is listed with its reason, so a new dependency fails until someone decides it is right.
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
    /// The types of <c>Shared</c> that know a feature, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> SharedOnFeatures = new(StringComparer.Ordinal)
    {
        ["ODC.Web.Shared.Access.AccessScope"] = "the access rules decide which documents a person sees (Document, its signers)",
        ["ODC.Web.Shared.Access.IAccessScope"] = "the same rules, as the features ask them",
    };

    /// <summary>
    /// The types of <c>Shared</c> that know more of the infrastructure than the database contexts, with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> SharedOnInfrastructure = new(StringComparer.Ordinal)
    {
        ["ODC.Web.Shared.Localization.LanguageCultureProvider"] = "reads the language claim of the access token (AppClaimTypes)",
    };

    /// <summary>
    /// The types of <c>Infrastructure</c> that know a feature's slices (beyond its entities), with the reason.
    /// </summary>
    private static readonly Dictionary<string, string> InfrastructureOnSlices = new(StringComparer.Ordinal)
    {
        ["ODC.Web.Infrastructure.Signatures.DocumentSignatureVerifier"] = "implements the documents' ISignatureVerifier with the signing feature's formats",
    };

    [Fact]
    public void Shared_knows_no_feature()
    {
        var failing = Failing(Types.InAssembly(App).That().ResideInNamespace("ODC.Web.Shared").ShouldNot().HaveDependencyOn("ODC.Web.Features"));

        Assert.True(failing.SetEquals(failing.Intersect(SharedOnFeatures.Keys)), Explain(failing.Except(SharedOnFeatures.Keys), ["ODC.Web.Features"]));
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
    public void The_infrastructure_knows_the_features_entities_not_their_slices()
    {
        // By type: a dependency on a namespace would count its sub-namespaces (Features.News covers News.Domain).
        var slices = App.GetTypes()
            .Where(static t => !t.IsNested && t.Namespace?.StartsWith("ODC.Web.Features.", StringComparison.Ordinal) == true && !IsEntityOrMapping(t))
            .Where(static t => !t.Namespace!.Split('.').Contains("Domain") && !t.Namespace.Split('.').Contains("Persistence"))
            .Where(static t => !t.Name.StartsWith('<'))
            .Select(static t => t.FullName!)
            .ToArray();

        // The service registration and the seeding put the features together; they are the composition, not a layer.
        var failing = Failing(Types.InAssembly(App)
            .That().ResideInNamespace("ODC.Web.Infrastructure")
            .And().DoNotResideInNamespace("ODC.Web.Infrastructure.Persistence.Seeding")
            .And().DoNotHaveName("DependencyInjection")
            .ShouldNot().HaveDependencyOnAny(slices));

        Assert.True(failing.SetEquals(failing.Intersect(InfrastructureOnSlices.Keys)), Explain(failing.Except(InfrastructureOnSlices.Keys), slices));
    }

    [Fact]
    public void The_exceptions_still_exist()
    {
        var names = App.GetTypes().Select(static t => t.FullName).ToHashSet(StringComparer.Ordinal);

        Assert.All(SharedOnFeatures.Keys.Concat(SharedOnInfrastructure.Keys).Concat(InfrastructureOnSlices.Keys), name => Assert.Contains(name, names));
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
    /// Whether a type is an entity or its EF Core configuration (an entity kept beside its slices, as
    /// <c>ActivationChallenge</c>, is still an entity).
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>Whether it is.</returns>
    private static bool IsEntityOrMapping(Type type)
    {
        return typeof(ODC.Web.Shared.Kernel.Entity).IsAssignableFrom(type)
            || type.GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Microsoft.EntityFrameworkCore.IEntityTypeConfiguration<>));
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
