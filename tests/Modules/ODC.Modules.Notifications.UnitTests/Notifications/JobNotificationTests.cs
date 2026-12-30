using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ODC.Modules.Integrations.Exchange.Queries.GetJob;
using ODC.Modules.Notifications.Notifications.Domain;
using ODC.Modules.Notifications.Notifications.Dtos;
using ODC.Modules.Notifications.Notifications.EventHandlers;
using ODC.Modules.Notifications.Notifications.Queries.ListNotifications;
using ODC.Modules.Notifications.Notifications.Services;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Persistence.Contexts;

namespace ODC.Modules.Notifications.UnitTests.Notifications;

/// <summary>
/// What the owner of an export or an import is told once it ends, and when what they were told counts as read.
/// </summary>
public sealed class JobNotificationTests : IClassFixture<PostgresDatabase>, IDisposable
{
    /// <summary>
    /// The organizations and people.
    /// </summary>
    private readonly TwoOrganizations _world;

    /// <summary>
    /// Initializes a new instance of the <see cref="JobNotificationTests"/> class on emptied test databases.
    /// </summary>
    /// <param name="database">The databases.</param>
    public JobNotificationTests(PostgresDatabase database)
    {
        ArgumentNullException.ThrowIfNull(database);
        database.Reset();
        _world = new TwoOrganizations(database.MasterOptions, database.OrganizationOptions);
    }

    /// <summary>
    /// Gets the cancellation token of the test.
    /// </summary>
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _world.Dispose();

    [Theory]
    [InlineData(true, JobOutcome.Succeeded, NotificationKind.ExportReady)]
    [InlineData(true, JobOutcome.Failed, NotificationKind.ExportFailed)]
    [InlineData(false, JobOutcome.AwaitingConfirmation, NotificationKind.ImportReady)]
    [InlineData(false, JobOutcome.Succeeded, NotificationKind.ImportFinished)]
    [InlineData(false, JobOutcome.Failed, NotificationKind.ImportFailed)]
    public async Task The_owner_is_told_what_became_of_the_job_with_a_link_to_it(bool isExport, JobOutcome outcome, NotificationKind expected)
    {
        var direction = isExport ? JobDirection.Export : JobDirection.Import;
        var job = await AddAsync(direction, outcome == JobOutcome.AwaitingConfirmation);

        await TellAsync(job, direction, outcome);

        var told = Assert.Single(await NotificationsAsync());
        Assert.Equal((expected, job.Id, $"/exchange/{job.Id}", "Контрагенти"), (told.Kind, told.EntityId, told.Link, told.Subject));
        Assert.Null(told.Actor);
        Assert.Null(told.ReadAt);
    }

    [Fact]
    public async Task The_request_to_confirm_is_settled_when_the_import_ends()
    {
        var job = await AddAsync(JobDirection.Import, checkedImport: true);
        await TellAsync(job, JobDirection.Import, JobOutcome.AwaitingConfirmation);

        await TellAsync(job, JobDirection.Import, JobOutcome.Succeeded);

        var told = await NotificationsAsync();
        Assert.NotNull(Assert.Single(told, static n => n.Kind == NotificationKind.ImportReady).ReadAt);
        Assert.Null(Assert.Single(told, static n => n.Kind == NotificationKind.ImportFinished).ReadAt);
    }

    [Fact]
    public async Task A_late_request_to_confirm_an_import_that_waits_no_more_tells_nothing()
    {
        var job = await AddAsync(JobDirection.Import, checkedImport: false);

        await TellAsync(job, JobDirection.Import, JobOutcome.AwaitingConfirmation);

        Assert.Empty(await NotificationsAsync());
    }

    [Fact]
    public async Task A_job_that_is_gone_tells_nothing()
    {
        var services = _world.As(_world.EmployeeA);
        var handler = new JobNotifications(services.Get<OrganizationDbContext>(), services.Get<INotifier>());

        await handler.HandleAsync(new JobFinished(Guid.NewGuid(), _world.EmployeeA.Id, JobDirection.Export, "documents.counterparties", JobOutcome.Succeeded), Token);

        Assert.Empty(await NotificationsAsync());
    }

    [Fact]
    public async Task Opening_a_job_that_ended_reads_what_was_told_of_it()
    {
        var job = await AddAsync(JobDirection.Import, checkedImport: true);
        await TellAsync(job, JobDirection.Import, JobOutcome.AwaitingConfirmation);

        (await Exchange().SendAsync(new GetJobQuery(job.Id))).Ok();

        Assert.NotNull(Assert.Single(await NotificationsAsync()).ReadAt);
    }

    [Fact]
    public async Task Looking_at_a_job_still_under_way_reads_nothing()
    {
        var job = await AddAsync(JobDirection.Export, checkedImport: false);
        await TellAsync(job, JobDirection.Export, JobOutcome.Succeeded);

        (await Exchange().SendAsync(new GetJobQuery(job.Id))).Ok();

        Assert.Null(Assert.Single(await NotificationsAsync()).ReadAt);
    }

    /// <summary>
    /// The services of the owner with the background jobs.
    /// </summary>
    /// <returns>The services.</returns>
    private TwoOrganizations.Services Exchange() => _world.As(_world.EmployeeA, static services =>
    {
        services.AddJobs(new ConfigurationBuilder().Build());
        services.AddSingleton<IDataProtectionProvider, EphemeralDataProtectionProvider>();
    });

    /// <summary>
    /// Writes a job of the employee, queued unless it is a checked import.
    /// </summary>
    /// <param name="direction">Whether it exports or imports.</param>
    /// <param name="checkedImport">Whether its check has ended.</param>
    /// <returns>The job.</returns>
    private async Task<BackgroundJob> AddAsync(JobDirection direction, bool checkedImport)
    {
        var now = DateTimeOffset.UtcNow;
        var job = new BackgroundJob(Guid.CreateVersion7(), direction, "documents.counterparties", 1, _world.EmployeeA.Id, "uk", null, null, "parameters", "seal", now);
        if (checkedImport)
        {
            job.Checked("report", 0, now, now.AddHours(24));
        }

        _world.Db.Add(job);
        await _world.Db.SaveChangesAsync(Token);
        return job;
    }

    /// <summary>
    /// Delivers the news of a job to its handler.
    /// </summary>
    /// <param name="job">The job.</param>
    /// <param name="direction">Its direction.</param>
    /// <param name="outcome">What became of it.</param>
    /// <returns>A task.</returns>
    private Task TellAsync(BackgroundJob job, JobDirection direction, JobOutcome outcome)
    {
        var services = _world.As(_world.EmployeeA);
        var handler = new JobNotifications(services.Get<OrganizationDbContext>(), services.Get<INotifier>());
        return handler.HandleAsync(new JobFinished(job.Id, _world.EmployeeA.Id, direction, job.Kind, outcome), Token);
    }

    /// <summary>
    /// The notifications of the employee.
    /// </summary>
    /// <returns>The notifications.</returns>
    private async Task<IReadOnlyList<NotificationDto>> NotificationsAsync()
        => (await _world.As(_world.EmployeeA).SendAsync(new ListNotificationsQuery())).Items;
}
