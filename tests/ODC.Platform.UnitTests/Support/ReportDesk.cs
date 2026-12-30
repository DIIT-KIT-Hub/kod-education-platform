using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;
using ODC.Platform.Shared.Identity;

namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The report service with a person, an organization and a moment of the tests: 29.12.2026, 14:05 in Kyiv.
/// </summary>
internal sealed class ReportDesk : IDisposable
{
    /// <summary>
    /// The moment of every file.
    /// </summary>
    public static readonly DateTimeOffset Moment = new(2026, 12, 29, 12, 5, 0, TimeSpan.Zero);

    /// <summary>
    /// The services the metrics need.
    /// </summary>
    private readonly ServiceProvider _services = new ServiceCollection().AddMetrics().BuildServiceProvider();

    /// <summary>
    /// Where the long files are made.
    /// </summary>
    private readonly TemporaryFolder _folder = new();

    /// <summary>
    /// Initializes a new instance of the <see cref="ReportDesk"/> class.
    /// </summary>
    /// <param name="lane">The lane (the usual one when omitted).</param>
    /// <param name="organization">The name of the organization; empty: the file belongs to none.</param>
    /// <param name="person">The name of the person.</param>
    /// <param name="divided">How a long list is divided (as in the cabinet when omitted).</param>
    public ReportDesk(ReportLane? lane = null, string organization = "Фонд «Приклад»", string? person = "Олена Коваль", ReportFileLimits? divided = null)
    {
        Lane = lane ?? new ReportLane();
        var context = new OrganizationContext();
        if (organization.Length > 0)
        {
            context.Enter(new Organization(Guid.NewGuid(), "ORG", organization, "odc_org_org"), OrganizationAccess.Member);
        }

        Spools = new ReportSpools(new BlobStores(Options.Create(new StorageOptions { PrivateRoot = _folder.Path }), Options.Create(new S3Options()), _folder.Environment), Space);
        Writer = new ReportWriter(
            Lane,
            context,
            new Person(person),
            new FakeTimeProvider(Moment),
            Spools,
            divided ?? new ReportFileLimits(),
            Limits,
            new OdcMetrics(_services.GetRequiredService<IMeterFactory>()),
            Log);
    }

    /// <summary>
    /// Gets the lane.
    /// </summary>
    public ReportLane Lane { get; }

    /// <summary>
    /// Gets the lane of the unit of work.
    /// </summary>
    public ReportLimits Limits { get; } = new();

    /// <summary>
    /// Gets the disk.
    /// </summary>
    public TwoOrganizations.ScriptedStorageSpace Space { get; } = new();

    /// <summary>
    /// Gets what makes the temporary files.
    /// </summary>
    public ReportSpools Spools { get; }

    /// <summary>
    /// Gets the log of the service.
    /// </summary>
    public RecordingLogger<ReportWriter> Log { get; } = new();

    /// <summary>
    /// Gets the service.
    /// </summary>
    public ReportWriter Writer { get; }

    /// <summary>
    /// Writes a table.
    /// </summary>
    /// <param name="table">The table.</param>
    /// <param name="format">The format.</param>
    /// <returns>The bytes of the file.</returns>
    public async Task<byte[]> WriteAsync(ReportTable table, ReportFormat format)
        => Bytes((await Writer.WriteAsync(table, format, "register", TestContext.Current.CancellationToken)).Ok().Content);

    /// <summary>
    /// Writes a sheet.
    /// </summary>
    /// <param name="paper">The sheet.</param>
    /// <returns>The bytes of the file.</returns>
    public async Task<byte[]> WriteAsync(ReportPaper paper)
        => Bytes((await Writer.WriteAsync(paper, "sheet", TestContext.Current.CancellationToken)).Ok().Content);

    /// <inheritdoc />
    public void Dispose()
    {
        Lane.Dispose();
        _services.Dispose();
        _folder.Dispose();
    }

    /// <summary>
    /// Reads a file.
    /// </summary>
    /// <param name="content">Its content.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Bytes(Stream content)
    {
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        content.Dispose();
        return copy.ToArray();
    }

    /// <summary>
    /// The person who asks for the files.
    /// </summary>
    /// <param name="name">The name.</param>
    private sealed class Person(string? name) : ICurrentUser
    {
        /// <inheritdoc />
        public bool IsAuthenticated => true;

        /// <inheritdoc />
        public Guid? Id { get; } = Guid.NewGuid();

        /// <inheritdoc />
        public string? DisplayName => name;

        /// <inheritdoc />
        public string? IpAddress => null;

        /// <inheritdoc />
        public IReadOnlySet<string> Permissions { get; } = new HashSet<string>(StringComparer.Ordinal);

        /// <inheritdoc />
        public bool Has(string permission) => false;
    }
}
