using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

namespace ODC.ArchitectureTests.MigrationHistory;

/// <summary>
/// Pins what every migration does (review R7-B01). The text of a released migration is pinned by the CI gate and the
/// methods it calls by <see cref="MigrationAssemblyTests"/>, yet its names are bound by the whole project: an alias
/// (<c>global using NpgsqlValueGenerationStrategy = ODC.Web.Hidden;</c>), or a type of the cabinet in a namespace around the
/// migration's, may give a name another meaning, and a constant of it leaves nothing in the IL but its value.
/// <see cref="CompiledSourceTests"/> refuses the known ways; here the result itself is compared: the operations each
/// migration builds up and down, written out in one form and hashed, are those of <c>MigrationOperations.txt</c>, a line per
/// migration of <c>MigrationList.txt</c>. A new migration is appended with <c>ODC_UPDATE_MIGRATION_LIST=1</c>, a squash
/// writes the file again with <c>ODC_UPDATE_MIGRATION_LIST=rewrite</c>, like the list; the CI gate
/// (<c>.github/migrations/migration-list-gate.mjs</c>) lets no fingerprint of a released migration change.
/// </summary>
public sealed class MigrationOperationsTests
{
    /// <summary>
    /// The environment variable that updates the file, the same as the list's.
    /// </summary>
    private const string Switch = "ODC_UPDATE_MIGRATION_LIST";

    /// <summary>
    /// The provider the migrations run on: a migration may ask for it while it builds its operations.
    /// </summary>
    private const string Provider = "Npgsql.EntityFrameworkCore.PostgreSQL";

    /// <summary>
    /// How the file is updated.
    /// </summary>
    private const string Command = "dotnet test tests/ODC.ArchitectureTests -c <your configuration> --no-build -- --filter-class ODC.ArchitectureTests.MigrationHistory.MigrationOperationsTests";

    /// <summary>
    /// What the message of a file whose only difference is new migrations starts with.
    /// </summary>
    private const string NewOnes = "New migrations have no fingerprint yet";

    /// <summary>
    /// The comment of a new file.
    /// </summary>
    private static readonly string[] Header =
    [
        "# What the migrations of MigrationList.txt do, one \"<context>|<migration id>|<SHA-256 of its operations>\" per line, in the",
        "# same order (MigrationOperationsTests). The fingerprint of a released migration never changes: the CI gate compares it.",
        "# A new migration is appended: ODC_UPDATE_MIGRATION_LIST=1 dotnet test tests/ODC.ArchitectureTests -c <configuration> --no-build -- --filter-class ODC.ArchitectureTests.MigrationHistory.MigrationOperationsTests",
        "# After a deliberate squash: ODC_UPDATE_MIGRATION_LIST=rewrite with the same command.",
    ];

    /// <summary>
    /// The columns of the rows the samples insert.
    /// </summary>
    private static readonly string[] Columns = ["x", "y"];

    [Fact]
    public void Every_migration_does_what_its_pinned_fingerprint_says()
    {
        var path = Path.Combine(ServerAssemblies.RepositoryRoot(), "tests", "ODC.ArchitectureTests", "MigrationHistory", "MigrationOperations.txt");
        var exists = File.Exists(path);
        var pinned = exists ? File.ReadAllLines(path).Where(static l => l.Length > 0 && !l.StartsWith('#')).ToList() : [];
        var actual = Actual();

        var mode = Environment.GetEnvironmentVariable(Switch);
        var problem = Compare(pinned, actual);
        if (mode == "rewrite" || (mode == "1" && problem is not null && problem.StartsWith(NewOnes, StringComparison.Ordinal)))
        {
            File.WriteAllText(path, string.Concat(Header.Concat(actual).Select(static l => l + "\n")));
            return;
        }

        Assert.True(exists, $"{path} is missing: nothing pins what the migrations do. Make it: set {Switch}=1 and run {Command}");
        Assert.True(problem is null, problem);
    }

    [Fact]
    public void A_changed_removed_or_reordered_fingerprint_fails_and_a_new_one_is_appended_on_purpose()
    {
        string[] pinned = ["Master|1_A|aa", "Organization|1_A|bb"];

        Assert.Null(Compare(pinned, pinned));
        Assert.StartsWith(NewOnes, Compare(pinned, ["Master|1_A|aa", "Master|2_B|cc", "Organization|1_A|bb"]), StringComparison.Ordinal);
        Assert.StartsWith(NewOnes, Compare([], pinned), StringComparison.Ordinal);
        string[][] refused =
        [
            ["Master|1_A|cc", "Organization|1_A|bb"],
            ["Master|1_A|cc", "Master|2_B|dd", "Organization|1_A|bb"],
            ["Organization|1_A|bb"],
            ["Organization|1_A|bb", "Master|1_A|aa"],
        ];
        Assert.All(refused, actual => Assert.StartsWith("Released migrations do something else", Compare(pinned, actual), StringComparison.Ordinal));
    }

    [Fact]
    public void Any_other_operation_value_or_order_gives_another_fingerprint()
    {
        Action<MigrationBuilder>[] different =
        [
            static _ => { },
            static b => b.Sql("SELECT 1"),
            static b => b.Sql("SELECT 2"),
            static b => b.Sql("SELECT 1", suppressTransaction: true),
            static b => Several(b, "SELECT 1", "SELECT 2"),
            static b => Several(b, "SELECT 2", "SELECT 1"),
            static b => Table(b, NpgsqlValueGenerationStrategy.IdentityByDefaultColumn, ReferentialAction.Cascade, "a"),

            // What a constant of another type under the same name compiles to: the same number, no name in the IL.
            static b => Table(b, (int)NpgsqlValueGenerationStrategy.IdentityByDefaultColumn, ReferentialAction.Cascade, "a"),
            static b => Table(b, NpgsqlValueGenerationStrategy.IdentityAlwaysColumn, ReferentialAction.Cascade, "a"),
            static b => Table(b, NpgsqlValueGenerationStrategy.IdentityByDefaultColumn, ReferentialAction.Restrict, "a"),
            static b => Table(b, NpgsqlValueGenerationStrategy.IdentityByDefaultColumn, ReferentialAction.Cascade, "b"),
            static b => Table(b, NpgsqlValueGenerationStrategy.IdentityByDefaultColumn, ReferentialAction.Cascade, null),
            static b => b.InsertData("a", Columns, Rows(1, "1", 2, "2")),
            static b => b.InsertData("a", Columns, Rows(1L, "1", 2, "2")),
            static b => b.InsertData("a", Columns, Rows(1, "1", 2, "3")),
        ];

        var up = different.Select(static o => Fingerprint(new Sample(o, static _ => { }))).ToList();
        var down = different.Skip(1).Select(static o => Fingerprint(new Sample(static _ => { }, o))).ToList();
        Assert.Equal(up.Count + down.Count, up.Concat(down).Distinct(StringComparer.Ordinal).Count());

        // The same operations give the same fingerprint, whatever line ends the source was checked out with.
        Assert.Equal(up, different.Select(static o => Fingerprint(new Sample(o, static _ => { }))));
        Assert.Equal(Fingerprint(new Sample(static b => b.Sql("SELECT\n1"), static _ => { })), Fingerprint(new Sample(static b => b.Sql("SELECT\r\n1"), static _ => { })));
    }

    [Fact]
    public void A_value_the_form_does_not_know_is_refused_not_left_out()
        => Assert.Throws<InvalidOperationException>(static () => Fingerprint(new Sample(static b => b.Sql("SELECT 1").Annotation("x", new StringBuilder("1")), static _ => { })));

    /// <summary>
    /// Compares the pinned fingerprints with the assembly's.
    /// </summary>
    /// <param name="pinned">The lines of the file.</param>
    /// <param name="actual">The assembly's.</param>
    /// <returns><see langword="null"/> when they are the same, else what is wrong (starting with <see cref="NewOnes"/> when
    /// the only difference is migrations the file does not name yet).</returns>
    private static string? Compare(IReadOnlyList<string> pinned, IReadOnlyList<string> actual)
    {
        if (!actual.Where(a => pinned.Contains(a, StringComparer.Ordinal)).SequenceEqual(pinned, StringComparer.Ordinal))
        {
            return $"Released migrations do something else than their fingerprints say, or are gone or reordered ({string.Join(", ", pinned.Except(actual, StringComparer.Ordinal))}): "
                + "the databases they ran in would differ from the ones they run in next. When no file of the migration changed, a name in it means something else now (an alias, a type of the cabinet around its namespace), "
                + $"or EF Core builds its operations differently. Only a squash on purpose writes the file again ({Switch}=rewrite).";
        }

        // A migration of another fingerprint than its pinned one was refused above, so what is left has none.
        var added = actual.Except(pinned, StringComparer.Ordinal).ToList();
        return added.Count == 0 ? null : $"{NewOnes}: {string.Join(", ", added)}. Append them: set {Switch}=1 and run {Command}";
    }

    /// <summary>
    /// The fingerprints of the host's migrations, <c>&lt;context&gt;|&lt;id&gt;|&lt;hash&gt;</c>: the master's first, each
    /// database's in the order they run.
    /// </summary>
    /// <returns>The lines.</returns>
    private static List<string> Actual()
        => ServerAssemblies.Host.GetTypes()
            .Where(static t => !t.IsAbstract && typeof(Migration).IsAssignableFrom(t))
            .Select(static t => (Type: t, t.GetCustomAttribute<MigrationAttribute>()!.Id, Context: t.GetCustomAttribute<DbContextAttribute>()!.ContextType.Name.Replace("DbContext", string.Empty, StringComparison.Ordinal)))
            .OrderBy(static t => t.Context == "Master" ? 0 : 1)
            .ThenBy(static t => t.Id, StringComparer.Ordinal)
            .Select(static t => $"{t.Context}|{t.Id}|{Fingerprint((Migration)Activator.CreateInstance(t.Type)!)}")
            .ToList();

    /// <summary>
    /// The SHA-256 of everything a migration does, up and down.
    /// </summary>
    /// <param name="migration">The migration.</param>
    /// <returns>The hash in lower-case hexadecimal.</returns>
    private static string Fingerprint(Migration migration)
    {
        migration.ActiveProvider = Provider;
        var text = new StringBuilder("up\n");
        foreach (var operation in migration.UpOperations)
        {
            Write(text, operation);
            text.Append('\n');
        }

        text.Append("down\n");
        foreach (var operation in migration.DownOperations)
        {
            Write(text, operation);
            text.Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>
    /// Writes a value in its one form: the same on every system and in every culture, with the type of whatever could be
    /// taken for another value.
    /// </summary>
    /// <param name="text">What is written to.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="InvalidOperationException">The form knows no such value.</exception>
    private static void Write(StringBuilder text, object? value)
    {
        switch (value)
        {
            case null:
                text.Append("null");
                break;
            case MigrationOperation operation:
                WriteOperation(text, operation);
                break;
            case string characters:
                text.Append('"').Append(Escaped(characters)).Append('"');
                break;
            case bool flag:
                text.Append(flag ? "true" : "false");
                break;
            case Enum named:
                text.Append(named.GetType().Name).Append('.').Append(named.ToString());
                break;
            case Type type:
                // Without the versions of assemblies a full name of a generic type holds.
                text.Append("type ").Append(type.ToString());
                break;
            case byte[] bytes:
                text.Append("0x").Append(Convert.ToHexString(bytes));
                break;
            case IFormattable moment when value is DateTime or DateTimeOffset or DateOnly or TimeOnly:
                text.Append(value.GetType().Name).Append(' ').Append(moment.ToString("O", CultureInfo.InvariantCulture));
                break;
            case IEnumerable items:
                WriteItems(text, items);
                break;
            case IFormattable formattable:
                text.Append(value.GetType().Name).Append(' ').Append(formattable.ToString(null, CultureInfo.InvariantCulture));
                break;
            default:
                throw new InvalidOperationException($"The fingerprint of a migration knows no value of the type {value.GetType()}: teach it one, so that nothing is left out unseen.");
        }
    }

    /// <summary>
    /// Writes a list, or an array of any rank with its lengths.
    /// </summary>
    /// <param name="text">What is written to.</param>
    /// <param name="items">The items.</param>
    private static void WriteItems(StringBuilder text, IEnumerable items)
    {
        if (items is Array { Rank: > 1 } array)
        {
            text.AppendJoin('x', Enumerable.Range(0, array.Rank).Select(array.GetLength));
        }

        text.Append('[');
        foreach (var item in items)
        {
            Write(text, item);
            text.Append(", ");
        }

        text.Append(']');
    }

    /// <summary>
    /// Writes an operation: its type, every property that says something, in the order of their names, and its annotations.
    /// A property at its type's default (<see langword="null"/>, <see langword="false"/>, zero, an empty list) is left out,
    /// so a property a later EF Core adds changes no fingerprint; a value held as an object (a column's default) and an
    /// empty array (an index whose every column descends) say something.
    /// </summary>
    /// <param name="text">What is written to.</param>
    /// <param name="operation">The operation.</param>
    private static void WriteOperation(StringBuilder text, MigrationOperation operation)
    {
        text.Append(operation.GetType().Name).Append('(');
        var properties = operation.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(static p => p.GetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0 && typeof(MigrationOperation).IsAssignableFrom(p.DeclaringType))
            .OrderBy(static p => p.Name, StringComparer.Ordinal);
        foreach (var property in properties)
        {
            var value = property.GetValue(operation);
            if (!IsDefault(property.PropertyType, value))
            {
                text.Append(property.Name).Append('=');
                Write(text, value);
                text.Append("; ");
            }
        }

        foreach (var annotation in operation.GetAnnotations().OrderBy(static a => a.Name, StringComparer.Ordinal))
        {
            text.Append('@').Append(Escaped(annotation.Name)).Append('=');
            Write(text, annotation.Value);
            text.Append("; ");
        }

        text.Append(')');
    }

    /// <summary>
    /// Whether a property's value says nothing.
    /// </summary>
    /// <param name="type">The property's type.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when it does not.</returns>
    private static bool IsDefault(Type type, object? value)
    {
        if (value is null)
        {
            return true;
        }

        if (type.IsValueType)
        {
            // A nullable one that holds a value, even its type's default, says something.
            return Nullable.GetUnderlyingType(type) is null && value.Equals(Activator.CreateInstance(type));
        }

        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>) && value is ICollection { Count: 0 };
    }

    /// <summary>
    /// A text that ends where its quote does, its line ends those of the repository.
    /// </summary>
    /// <param name="characters">The text.</param>
    /// <returns>The escaped text.</returns>
    private static string Escaped(string characters)
        => characters.Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    /// <summary>
    /// Two rows of the samples' table.
    /// </summary>
    /// <param name="first">The number of the first row.</param>
    /// <param name="firstText">The text of the first row.</param>
    /// <param name="second">The number of the second row.</param>
    /// <param name="secondText">The text of the second row.</param>
    /// <returns>The rows.</returns>
    private static object[,] Rows(object first, string firstText, object second, string secondText)
    {
        var rows = new object[2, 2];
        rows[0, 0] = first;
        rows[0, 1] = firstText;
        rows[1, 0] = second;
        rows[1, 1] = secondText;
        return rows;
    }

    /// <summary>
    /// Two statements in their order.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="first">The first.</param>
    /// <param name="second">The second.</param>
    private static void Several(MigrationBuilder builder, string first, string second)
    {
        builder.Sql(first);
        builder.Sql(second);
    }

    /// <summary>
    /// A table like a migration's.
    /// </summary>
    /// <param name="builder">The builder.</param>
    /// <param name="strategy">How its identifier is generated.</param>
    /// <param name="onDelete">What a deletion of the row it points at does.</param>
    /// <param name="defaultValue">The default of its text.</param>
    private static void Table(MigrationBuilder builder, object strategy, ReferentialAction onDelete, string? defaultValue)
        => builder.CreateTable(
            "a",
            table => new
            {
                Id = table.Column<int>().Annotation("Npgsql:ValueGenerationStrategy", strategy),
                Name = table.Column<string>(defaultValue: defaultValue),
            },
            constraints: table => table.ForeignKey("fk", x => x.Id, "b", "id", onDelete: onDelete));

    /// <summary>
    /// A migration of the given operations.
    /// </summary>
    /// <param name="up">What it does.</param>
    /// <param name="down">What takes it back.</param>
    private sealed class Sample(Action<MigrationBuilder> up, Action<MigrationBuilder> down) : Migration
    {
        /// <inheritdoc/>
        protected override void Up(MigrationBuilder migrationBuilder) => up(migrationBuilder);

        /// <inheritdoc/>
        protected override void Down(MigrationBuilder migrationBuilder) => down(migrationBuilder);
    }
}
