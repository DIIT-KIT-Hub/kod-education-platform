using System.Reflection;
using System.Text.RegularExpressions;
using ODC.Platform.Shared.Domain.Audit;

namespace ODC.ArchitectureTests.Operations;

/// <summary>
/// The operator's guide of alerts and incidents (<c>docs/INCIDENT-RESPONSE.md</c>, audit OPS-08) names only events the
/// audit trail knows: an alert on a renamed event would stay silent for ever.
/// </summary>
public sealed partial class IncidentResponseTests
{
    [Fact]
    public void Every_audited_event_of_the_guide_exists()
    {
        var actions = typeof(AuditActions).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static f => f.IsLiteral)
            .Select(static f => (string)f.GetRawConstantValue()!)
            .ToHashSet(StringComparer.Ordinal);
        var families = actions.Select(static a => a[..a.IndexOf('.', StringComparison.Ordinal)]).ToHashSet(StringComparer.Ordinal);

        var named = EventName().Matches(Guide())
            .Select(static m => m.Groups["name"].Value)
            .Where(n => families.Contains(n[..n.IndexOf('.', StringComparison.Ordinal)]))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.True(named.Count > 15, "The guide names too few audited events: is its format still the one this test reads?");
        Assert.DoesNotContain(named, n => !actions.Contains(n));
    }

    [Theory]
    [InlineData("audit.chain-broken")]
    [InlineData("auth.locked-out")]
    [InlineData("signing.tax-number-taken")]
    [InlineData("storage.platform-key-lost")]
    [InlineData("maintenance.scheduled")]
    [InlineData("maintenance.changed")]
    [InlineData("maintenance.started")]
    [InlineData("maintenance.ended")]
    [InlineData("maintenance.cancelled")]
    [InlineData("maintenance.bypass-started")]
    [InlineData("maintenance.bypass-ended")]
    [InlineData("Refresh token reuse")]
    [InlineData("odc.log.failures")]
    [InlineData("/health/ready")]
    public void The_guide_has_the_alert(string signal)
        => Assert.Contains(signal, Guide(), StringComparison.Ordinal);

    /// <summary>
    /// Reads the guide.
    /// </summary>
    /// <returns>Its text.</returns>
    private static string Guide()
        => File.ReadAllText(Path.Combine(ServerAssemblies.RepositoryRoot(), "docs", "INCIDENT-RESPONSE.md"));

    /// <summary>
    /// A name in code quotes (or in quotes of SQL) that has the form of an audited event.
    /// </summary>
    /// <returns>The expression.</returns>
    [GeneratedRegex("[`'](?<name>[a-z]+\\.[a-z-]+)[`']", RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex EventName();
}
