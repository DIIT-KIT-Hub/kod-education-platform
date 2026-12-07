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
        string[] forbidden = ["NpgsqlConnection", "OrganizationDatabases", "OrganizationDatabaseAdmin", "OrganizationSecrets", "FileKeys", "EncryptedFile"];

        // The host's own log table (ConnectionStrings:Logs, else the master): it gets its index there, never in an
        // organization's database.
        var exempt = Path.Combine("ODC.Web", "Logging", "LoggingExtensions.cs");
        var violations = Sources()
            .Where(f => f.Relative != exempt && (f.Relative.StartsWith("Modules", StringComparison.Ordinal) || f.Relative.StartsWith("ODC.Web", StringComparison.Ordinal)))
            .SelectMany(f => f.Lines.Where(l => forbidden.Any(word => l.Contains(word, StringComparison.Ordinal))).Select(l => $"{f.Relative}: {l.Trim()}"))
            .ToList();

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Organization_files_are_stored_only_through_the_storage()
    {
        // The private folder is reached through LocalFileStorage / LocalMediaStorage (encrypted, per owner); the lifecycle
        // and the backups move whole organization folders; the usage adds up their sizes.
        string[] allowed =
        [
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "LocalFileStorage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "StorageOptions.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Files", "StorageUsage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Media", "LocalMediaStorage.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Lifecycle", "OrganizationProvisioning.cs"),
            Path.Combine("ODC.Platform", "Infrastructure", "Tenancy", "Databases", "OrganizationBackups.cs"),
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
