using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using ODC.Web.Hosting;

namespace ODC.ArchitectureTests.MigrationHistory;

/// <summary>
/// Pins the migrations of both databases (review R5-N02). A migration that was released is carried by every database
/// and backup made with it, so it is never removed, renamed or reordered: the checked-in <c>MigrationList.txt</c> names
/// them in order and the assembly must start with exactly that list. A new migration is appended on purpose
/// (<c>ODC_UPDATE_MIGRATION_LIST=1</c> appends what is new and refuses anything else); squashing the migrations
/// (databases and backups made before it can no longer be migrated or restored) writes the file again with
/// <c>ODC_UPDATE_MIGRATION_LIST=rewrite</c>.
/// </summary>
public sealed class MigrationListTests
{
    /// <summary>
    /// The environment variable that updates the list.
    /// </summary>
    private const string Switch = "ODC_UPDATE_MIGRATION_LIST";

    /// <summary>
    /// What the message of a list whose only difference is new migrations starts with.
    /// </summary>
    private const string NewOnes = "New migrations are not in the list yet";

    [Fact]
    public void The_migrations_of_both_databases_are_the_pinned_ones_and_new_ones_after_them()
    {
        var path = Path.Combine(RepositoryRoot(), "tests", "ODC.ArchitectureTests", "MigrationHistory", "MigrationList.txt");
        var lines = File.ReadAllLines(path);
        var pinned = lines.Where(static l => l.Length > 0 && !l.StartsWith('#')).ToList();
        var actual = Actual();

        var mode = Environment.GetEnvironmentVariable(Switch);
        if (mode == "rewrite")
        {
            File.WriteAllLines(path, lines.Where(static l => l.StartsWith('#')).Concat(actual));
            return;
        }

        var problem = Compare(pinned, actual);
        if (problem is not null && mode == "1" && problem.StartsWith(NewOnes, StringComparison.Ordinal))
        {
            File.WriteAllLines(path, lines.Where(static l => l.StartsWith('#')).Concat(actual));
            return;
        }

        Assert.True(problem is null, problem);
    }

    [Fact]
    public void An_unchanged_list_is_accepted()
    {
        Assert.Null(Compare(["Master|1_A", "Master|2_B", "Organization|1_A"], ["Master|1_A", "Master|2_B", "Organization|1_A"]));
    }

    [Fact]
    public void A_new_migration_must_be_added_to_the_list_on_purpose()
    {
        var problem = Compare(["Master|1_A", "Organization|1_A"], ["Master|1_A", "Master|2_B", "Organization|1_A"]);

        Assert.NotNull(problem);
        Assert.StartsWith(NewOnes, problem, StringComparison.Ordinal);
        Assert.Contains("Master|2_B", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_removed_migration_fails()
    {
        var problem = Compare(["Master|1_A", "Master|2_B", "Organization|1_A"], ["Master|1_A", "Organization|1_A"]);

        Assert.NotNull(problem);
        Assert.DoesNotContain(NewOnes, problem, StringComparison.Ordinal);
        Assert.Contains("Master|2_B", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_renamed_migration_fails_even_when_another_is_new()
    {
        var problem = Compare(["Master|1_A", "Organization|1_A"], ["Master|1_Renamed", "Master|2_B", "Organization|1_A"]);

        Assert.NotNull(problem);
        Assert.DoesNotContain(NewOnes, problem, StringComparison.Ordinal);
        Assert.Contains("Master|1_A", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_migration_inserted_before_a_released_one_fails()
    {
        var problem = Compare(["Master|2_B", "Organization|1_A"], ["Master|1_A", "Master|2_B", "Organization|1_A"]);

        Assert.NotNull(problem);
        Assert.DoesNotContain(NewOnes, problem, StringComparison.Ordinal);
    }

    [Fact]
    public void The_assembly_has_migrations_of_both_databases_in_order()
    {
        var actual = Actual();

        Assert.Contains(actual, static l => l.StartsWith("Master|", StringComparison.Ordinal));
        Assert.Contains(actual, static l => l.StartsWith("Organization|", StringComparison.Ordinal));
        Assert.Equal(actual.Count, actual.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    /// Compares the pinned list with the assembly's.
    /// </summary>
    /// <param name="pinned">The checked-in list.</param>
    /// <param name="actual">The assembly's migrations.</param>
    /// <returns>Null when they are the same, else what is wrong (starting with <see cref="NewOnes"/> when the only
    /// difference is migrations after the pinned ones).</returns>
    private static string? Compare(IReadOnlyList<string> pinned, IReadOnlyList<string> actual)
    {
        foreach (var context in pinned.Concat(actual).Select(static l => l[..l.IndexOf('|', StringComparison.Ordinal)]).Distinct(StringComparer.Ordinal))
        {
            var was = pinned.Where(l => l.StartsWith(context + "|", StringComparison.Ordinal)).ToList();
            var now = actual.Where(l => l.StartsWith(context + "|", StringComparison.Ordinal)).ToList();
            if (!now.Take(was.Count).SequenceEqual(was, StringComparer.Ordinal))
            {
                return $"A released {context} migration was removed, renamed or reordered ({string.Join(", ", was.Except(now, StringComparer.Ordinal))} no longer there, or the order changed): "
                    + "databases and backups made with it could not be migrated. Restore it. Only squashing the migrations on purpose writes the list again (ODC_UPDATE_MIGRATION_LIST=rewrite).";
            }
        }

        var added = actual.Except(pinned, StringComparer.Ordinal).ToList();
        return added.Count == 0
            ? null
            : $"{NewOnes}: {string.Join(", ", added)}. Append them: set {Switch}=1 and run dotnet test tests/ODC.ArchitectureTests -c <your configuration> --no-build -- --filter-class ODC.ArchitectureTests.MigrationHistory.MigrationListTests";
    }

    /// <summary>
    /// Reads the migrations of the host's assembly: <c>&lt;context&gt;|&lt;id&gt;</c>, the master's first, each database's
    /// in the order they run (EF Core orders by id).
    /// </summary>
    /// <returns>The lines.</returns>
    private static List<string> Actual()
        => typeof(OperatorCommands).Assembly.GetTypes()
            .Select(static type => (Type: type, Migration: type.GetCustomAttributes(typeof(MigrationAttribute), false).OfType<MigrationAttribute>().FirstOrDefault(), Context: type.GetCustomAttributes(typeof(DbContextAttribute), false).OfType<DbContextAttribute>().FirstOrDefault()))
            .Where(static t => t.Migration is not null && t.Context is not null)
            .Select(static t => (Context: t.Context!.ContextType.Name.Replace("DbContext", string.Empty, StringComparison.Ordinal), t.Migration!.Id))
            .OrderBy(static t => t.Context == "Master" ? 0 : 1)
            .ThenBy(static t => t.Id, StringComparer.Ordinal)
            .Select(static t => $"{t.Context}|{t.Id}")
            .ToList();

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
}
