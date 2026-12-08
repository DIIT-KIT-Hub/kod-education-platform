using NetArchTest.Rules;

namespace ODC.UnitTests.Architecture;

/// <summary>
/// The rules that keep an organization's data in its own database: an organization's database is opened only through the
/// organization of the unit of work (never built by hand), the organization of a unit of work is chosen only by the
/// request pipeline or the server's own scopes, and only the platform's infrastructure knows the databases' credentials.
/// </summary>
public sealed class TenancyArchitectureTests
{
    /// <summary>
    /// The places that may choose the organization of a unit of work.
    /// </summary>
    private static readonly string[] OrganizationChoosers =
    [
        Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Routing", "OrganizationMiddleware.cs"),
        Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Across", "OrganizationScopes.cs"),
        Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Routing", "OrganizationHubFilter.cs"),
    ];

    [Fact]
    public void An_organization_database_is_never_built_by_hand_outside_its_administration()
    {
        var violations = Sources()
            .Where(static f => f.Relative != Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Databases", "OrganizationDatabaseAdmin.cs"))
            .SelectMany(static f => f.Lines.Where(static l => l.Contains("new OrganizationDbContext(", StringComparison.Ordinal)).Select(l => $"{f.Relative}: {l.Trim()}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Only_the_request_pipeline_and_the_server_scopes_choose_an_organization()
    {
        var violations = Sources()
            .Where(static f => !OrganizationChoosers.Contains(f.Relative))
            .SelectMany(static f => f.Lines.Where(static l => l.Contains("OrganizationContext>().Enter(", StringComparison.Ordinal) || l.Contains("organization.Enter(", StringComparison.Ordinal)).Select(l => $"{f.Relative}: {l.Trim()}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Modules_and_the_host_know_neither_connections_nor_the_secrets_of_databases_and_files()
    {
        // Checked on the compiled code, so a fully qualified name, a global using or a var counts as much as a using.
        string[] forbidden =
        [
            "Npgsql.NpgsqlConnection",
            "Npgsql.NpgsqlDataSource",
            "ODC.Platform.Infrastructure.Tenancy.Databases.OrganizationDatabases",
            "ODC.Platform.Infrastructure.Tenancy.Databases.OrganizationDatabaseAdmin",
            "ODC.Platform.Infrastructure.Tenancy.Registry.OrganizationSecrets",
            "ODC.Platform.Infrastructure.Files.FileKeys",
            "ODC.Platform.Infrastructure.Files.EncryptedFile",
        ];

        // The host's own log table (ConnectionStrings:Logs, else the master): it gets its index there, never in an
        // organization's database.
        const string Exempt = "ODC.Web.Logging.LoggingExtensions";
        var violations =
            from assembly in ServerAssemblies.Modules.Append(ServerAssemblies.Host)
            from type in Types.InAssembly(assembly).ShouldNot().HaveDependencyOnAny(forbidden).GetResult().FailingTypeNames ?? []
            where type.Split('+', '/')[0] != Exempt
            select $"{assembly.GetName().Name}: {type}";

        Assert.Empty(violations);
    }

    [Fact]
    public void The_forbidden_types_of_the_modules_and_the_host_still_exist()
    {
        string[] names = ["Tenancy.Databases.OrganizationDatabases", "Tenancy.Databases.OrganizationDatabaseAdmin", "Tenancy.Registry.OrganizationSecrets", "Files.FileKeys", "Files.EncryptedFile"];

        Assert.All(names, name => Assert.NotNull(ServerAssemblies.Platform.GetType("ODC.Platform.Infrastructure." + name)));
        Assert.NotNull(ServerAssemblies.Host.GetType("ODC.Web.Logging.LoggingExtensions"));
    }

    [Fact]
    public void Organization_files_are_stored_only_through_the_storage()
    {
        // The private folder is reached through LocalFileStorage / LocalMediaStorage (encrypted, per owner); the lifecycle
        // and the backups move whole organization folders; the usage adds up their sizes; the archive of a deleted
        // organization's audit trail is encrypted with the platform's key.
        string[] allowed =
        [
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "LocalFileStorage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "StorageOptions.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "StorageUsage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Media", "LocalMediaStorage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Lifecycle", "OrganizationProvisioning.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Databases", "OrganizationBackups.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Lifecycle", "AuditTrailArchive.cs"),
        ];
        var violations = Sources()
            .Where(f => !allowed.Contains(f.Relative))
            .SelectMany(static f => f.Lines.Where(static l => l.Contains("PrivateRoot", StringComparison.Ordinal) || l.Contains("OrganizationFolder(", StringComparison.Ordinal)).Select(l => $"{f.Relative}: {l.Trim()}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    /// <summary>
    /// The C# sources of the server's projects (without the build output and the migrations).
    /// </summary>
    /// <returns>Each file's path relative to <c>src</c> (<c>ODC.Platform/…</c>, <c>Modules/ODC.Modules.People/…</c>) and its lines.</returns>
    private static IEnumerable<(string Relative, string[] Lines)> Sources()
    {
        var src = Path.Combine(ServerAssemblies.RepositoryRoot(), "src");
        return ServerAssemblies.SourceProjects()
            .SelectMany(ServerAssemblies.SourceFiles)
            .Select(file => (Relative: Path.GetRelativePath(src, file), File: file))
            .Where(static f => !f.Relative.Split(Path.DirectorySeparatorChar).Contains("Migrations"))
            .Select(static f => (f.Relative, File.ReadAllLines(f.File)));
    }
}
