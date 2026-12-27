using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.CaseFiles.Commands.AcknowledgeIntegrityFailure;
using ODC.Modules.Documents.CaseFiles.Domain;
using ODC.Modules.Documents.CaseFiles.Options;
using ODC.Modules.Documents.CaseFiles.Persistence;
using ODC.Modules.Documents.CaseFiles.Queries.ListIntegrityChecks;
using ODC.Modules.Documents.CaseFiles.Services;
using ODC.Modules.Documents.Documents.Persistence;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.UnitTests.CaseFiles;

/// <summary>
/// The regular check of the stored files of filed documents.
/// </summary>
/// <param name="database">The test databases of the class.</param>
public sealed class DocumentIntegrityTests(PostgresDatabase database) : CaseFileTestBase(database), IClassFixture<PostgresDatabase>
{
    [Fact]
    public async Task Whole_files_are_recorded_once_and_checked_again_after_the_interval()
    {
        var id = await FiledAsync();

        Assert.Equal(0, await CheckAsync());
        var first = await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token);
        Assert.Equal((id, null), (first.DocumentId, first.Failure));

        Pass(TimeSpan.FromDays(1));
        _ = await CheckAsync();
        Assert.Equal(first.CheckedAt, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).CheckedAt);
        Pass(TimeSpan.FromDays(30));
        _ = await CheckAsync();
        Assert.Equal(World.Clock.Now, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).CheckedAt);
    }

    [Theory]
    [InlineData(false, IntegrityFailure.FileChanged)]
    [InlineData(true, IntegrityFailure.FileMissing)]
    public async Task A_changed_or_missing_file_is_told_until_somebody_acknowledges_it(bool isMissing, IntegrityFailure expected)
    {
        var id = await FiledAsync();
        var key = await KeyAsync(id);
        if (isMissing)
        {
            _ = World.Files.Stored.Remove(key);
        }
        else
        {
            World.Files.Stored[key] = "інший вміст"u8.ToArray();
        }

        Assert.Equal(1, await CheckAsync());
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
        var item = Assert.Single((await Member(Keeper).SendAsync(new ListIntegrityChecksQuery())).Documents.Items);
        Assert.Equal((id, expected, null), (item.DocumentId, item.Failure, item.AcknowledgedAt));

        Assert.True((await Member(Keeper).SendAsync(new AcknowledgeIntegrityFailureCommand(id))).IsSuccess);
        Assert.Equal(0, await CheckAsync());

        // The same failure found again is neither told nor asked about anew.
        Pass(TimeSpan.FromDays(31));
        Assert.Equal(0, await CheckAsync());
        Assert.Single(World.Audit.Actions(), AuditActions.DocumentIntegrityFailed);
    }

    [Fact]
    public async Task The_report_is_sorted_by_every_column_and_never_by_a_title_that_is_not_told()
    {
        var first = await SignedAsync();
        await FileAsync(first, await OpenCaseAsync(Details("01-02")));
        World.Files.Stored[await KeyAsync(first)] = "інший вміст"u8.ToArray();
        _ = await CheckAsync();
        Pass(TimeSpan.FromDays(1));
        var second = await SignedAsync();
        await FileAsync(second, await OpenCaseAsync(Details("01-01")));
        _ = World.Files.Stored.Remove(await KeyAsync(second));
        _ = await CheckAsync();
        _ = await Dated.Documents.Where(d => d.Id == first).ExecuteUpdateAsync(static s => s.SetProperty(static d => d.Title, "Ялинка"), Token);
        _ = await Dated.Documents.Where(d => d.Id == second).ExecuteUpdateAsync(static s => s.SetProperty(static d => d.Title, "Акт"), Token);

        Assert.Equal([second, first], await SortedAsync(Keeper, "title"));
        Assert.Equal([first, second], await SortedAsync(Keeper, "title", descending: true));
        Assert.Equal([first, second], await SortedAsync(Keeper, "number"));
        Assert.Equal([second, first], await SortedAsync(Keeper, "number", descending: true));
        Assert.Equal([second, first], await SortedAsync(Keeper, "case"));
        Assert.Equal([first, second], await SortedAsync(Keeper, "case", descending: true));
        Assert.Equal([second, first], await SortedAsync(Keeper, "failure"));
        Assert.Equal([first, second], await SortedAsync(Keeper, "failure", descending: true));
        Assert.Equal([first, second], await SortedAsync(Keeper, "failed"));
        Assert.Equal([second, first], await SortedAsync(Keeper, "failed", descending: true));
        Assert.Equal([first, second], await SortedAsync(Keeper, "checked"));
        Assert.Equal([second, first], await SortedAsync(Keeper, "checked", descending: true));
        Assert.Equal(2, (await SortedAsync(Keeper, "until")).Count);

        // Whoever is not told the titles gets one order both ways.
        var narrow = World.Person("narrow.a@example.com", "Руденко", "Роман", World.World.A, AddRole("narrow-keeper", Permissions.Documents.View, Permissions.Documents.KeepCaseFiles));
        Assert.Equal(await SortedAsync(narrow, "title"), await SortedAsync(narrow, "title", descending: true));
    }

    [Fact]
    public async Task A_changed_signature_is_found_too()
    {
        var id = await FiledAsync();
        var key = await Dated.DocumentSignatures.Where(s => s.DocumentId == id).Select(static s => s.File.StorageKey).SingleAsync(Token);
        World.Files.Stored[key] = "інший підпис"u8.ToArray();

        Assert.Equal(1, await CheckAsync());
        Assert.Equal(IntegrityFailure.SignatureChanged, (await Dated.DocumentIntegrityChecks.AsNoTracking().SingleAsync(Token)).Failure);
    }

    [Fact]
    public void A_failure_that_is_over_and_comes_back_is_new()
    {
        var check = new DocumentIntegrityCheck(Guid.NewGuid());

        Assert.True(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start));
        Assert.True(check.Acknowledge(Guid.NewGuid(), DocumentWorld.Start));
        Assert.False(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start.AddDays(1)));
        Assert.False(check.Record(null, null, DocumentWorld.Start.AddDays(2)));
        Assert.True(check.Record(IntegrityFailure.FileMissing, null, DocumentWorld.Start.AddDays(3)));
        Assert.Null(check.AcknowledgedAt);
    }

    [Fact]
    public async Task After_a_restart_the_readiness_tells_of_the_failures_the_databases_remember()
    {
        var id = await DamagedAsync();
        await using var services = Services();
        var alerts = new IntegrityAlerts();

        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));

        // The answer is enough for a minute.
        Assert.True((await Member(Keeper).SendAsync(new AcknowledgeIntegrityFailureCommand(id))).IsSuccess);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));
        Pass(OrganizationAlerts.ReadingInterval);
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, alerts));
    }

    [Fact]
    public async Task An_organization_that_does_not_answer_keeps_what_the_memory_knows()
    {
        _ = await DamagedAsync();
        await using var services = Services(isDown: true);
        var alerts = new IntegrityAlerts();

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, alerts));

        alerts.Set(World.World.A.Id, 1);
        Pass(OrganizationAlerts.ReadingInterval);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));
    }

    [Fact]
    public async Task The_databases_are_not_asked_once_the_first_round_finished()
    {
        await using var services = Services();
        var alerts = new IntegrityAlerts();
        using var maintenance = new MaintenanceState(services.GetRequiredService<IServiceScopeFactory>(), World.Clock, NullLogger<MaintenanceState>.Instance);
        using var service = new CaseFileIntegrityService(Registry(), Scopes(services), alerts, Options.Create(new LongTermOptions { Enabled = true }), new MaintenancePause(maintenance, Options.Create(new MaintenanceOptions()), World.Clock), World.Clock, NullLogger<CaseFileIntegrityService>.Instance);
        await service.RunOnceAsync(Token);

        // Found by another server since: this one learns of it in its next round.
        _ = await DamagedAsync();
        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, alerts));
        await service.RunOnceAsync(Token);
        Assert.Equal(HealthStatus.Degraded, await StatusAsync(services, alerts));
    }

    [Fact]
    public async Task Nothing_is_asked_while_the_checks_are_off()
    {
        _ = await DamagedAsync();
        await using var services = Services();

        Assert.Equal(HealthStatus.Healthy, await StatusAsync(services, new IntegrityAlerts(), isEnabled: false));
    }

    /// <summary>
    /// Runs the server's work in the organizations of a process.
    /// </summary>
    /// <param name="services">The services of the process.</param>
    /// <returns>The runner.</returns>
    private static OrganizationScopes Scopes(ServiceProvider services)
        => new(services.GetRequiredService<IServiceScopeFactory>(), new OrganizationSchema(), NullLogger<OrganizationScopes>.Instance);

    /// <summary>
    /// A filed document whose file was changed, found by a round of the check.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> DamagedAsync()
    {
        var id = await FiledAsync();
        World.Files.Stored[await KeyAsync(id)] = "інший вміст"u8.ToArray();
        Assert.Equal(1, await CheckAsync());
        return id;
    }

    /// <summary>
    /// The services of a process that has just started: the organizations share the database of the tests.
    /// </summary>
    /// <param name="isDown">Whether the databases of the organizations do not answer.</param>
    /// <returns>The services.</returns>
    private ServiceProvider Services(bool isDown = false) => new ServiceCollection()
        .AddScoped<OrganizationContext>()
        .AddScoped(_ => isDown ? throw new InvalidOperationException("The database is down") : World.OpenContext())
        .AddScoped(provider => new DocumentIntegrity(
            provider.GetRequiredService<OrganizationDbContext>(),
            World.Files,
            World.Audit,
            Options.Create(new LongTermOptions { Enabled = true }),
            World.Clock,
            NullLogger<DocumentIntegrity>.Instance))
        .BuildServiceProvider();

    /// <summary>
    /// The registry of the cabinet.
    /// </summary>
    /// <returns>The registry.</returns>
    private OrganizationRegistry Registry() => Member(Keeper).Get<OrganizationRegistry>();

    /// <summary>
    /// Asks the readiness as the probe does: the check is made anew each time, the alerts are the process's.
    /// </summary>
    /// <param name="services">The services of the process.</param>
    /// <param name="alerts">Its alerts.</param>
    /// <param name="isEnabled">Whether the files are checked regularly.</param>
    /// <returns>The status.</returns>
    private async Task<HealthStatus> StatusAsync(ServiceProvider services, IntegrityAlerts alerts, bool isEnabled = true)
    {
        var check = new IntegrityHealthCheck(alerts, Registry(), Scopes(services), Options.Create(new LongTermOptions { Enabled = isEnabled }), World.Clock, NullLogger<IntegrityHealthCheck>.Instance);
        return (await check.CheckHealthAsync(new HealthCheckContext(), Token)).Status;
    }

    /// <summary>
    /// The damaged documents in an order.
    /// </summary>
    /// <param name="user">Who reads.</param>
    /// <param name="key">The sort key.</param>
    /// <param name="descending">Whether the greatest comes first.</param>
    /// <returns>The documents.</returns>
    private async Task<List<Guid>> SortedAsync(User user, string key, bool descending = false)
        => [.. (await Member(user).SendAsync(new ListIntegrityChecksQuery { SortBy = key, Descending = descending })).Documents.Items.Select(static d => d.DocumentId)];

    /// <summary>
    /// A signed document in a case.
    /// </summary>
    /// <returns>The document.</returns>
    private async Task<Guid> FiledAsync()
    {
        var id = await SignedAsync();
        await FileAsync(id, await OpenCaseAsync());
        return id;
    }

    /// <summary>
    /// One round of the check.
    /// </summary>
    /// <returns>How many failures nobody acknowledged.</returns>
    private Task<int> CheckAsync() => Member(Keeper).Get<DocumentIntegrity>().RunAsync(Token);
}
