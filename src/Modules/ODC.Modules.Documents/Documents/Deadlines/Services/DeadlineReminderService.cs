using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Acquaintance.Services;
using ODC.Modules.Documents.Appeals.Services;
using ODC.Modules.Documents.Documents.Contracts.Services;
using ODC.Modules.Documents.Documents.Deadlines.Options;
using ODC.Modules.Documents.Documents.External.Services;
using ODC.Modules.Documents.Resolutions.Services;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;

namespace ODC.Modules.Documents.Documents.Deadlines.Services;

/// <summary>
/// Every <see cref="DeadlineOptions.Period"/> reminds of the deadlines of every ready organization
/// (<see cref="DeadlineReminders"/>, of the people without an account <see cref="ExternalReminders"/>), of its resolutions (<see cref="ResolutionReminders"/>)
/// and citizens' appeals (<see cref="AppealReminders"/>), each in a scope of its own: one that is behind or fails is logged and left for the
/// next round.
/// </summary>
/// <param name="registry">The registry of organizations.</param>
/// <param name="scopes">Runs the work in an organization.</param>
/// <param name="options">The period.</param>
/// <param name="pause">Holds the rounds during a maintenance.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class DeadlineReminderService(
    OrganizationRegistry registry,
    OrganizationScopes scopes,
    IOptions<DeadlineOptions> options,
    MaintenancePause pause,
    TimeProvider time,
    ILogger<DeadlineReminderService> logger) : BackgroundService
{
    /// <summary>
    /// Reminds in every ready organization once.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many participants are reminded.</returns>
    internal async Task<int> RunOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var organization in await registry.GetAllAsync(cancellationToken))
        {
            var (done, reminded) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<DeadlineReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (done)
            {
                total += reminded;
            }

            // The letters to the people without an account count against limits of their own.
            var (invitedDone, invited) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<ExternalReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (invitedDone)
            {
                total += invited;
            }

            // The rounds of acquaintance have a unit of work of their own: neither spoils the other.
            var (roundsDone, rounds) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<AcquaintanceReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (roundsDone)
            {
                total += rounds;
            }

            // A scope of their own: a failure of one kind of reminders never keeps the other back.
            var (doneToo, assigned) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<ResolutionReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (doneToo)
            {
                total += assigned;
            }

            // So have the contracts: their prolongations and the reminders of their ends.
            var (contractsDone, contracts) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<ContractReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (contractsDone)
            {
                total += contracts;
            }

            var (appealsDone, appeals) = await scopes.TryRunAsync(
                organization,
                services => services.GetRequiredService<AppealReminders>().RunAsync(cancellationToken),
                cancellationToken);
            if (appealsDone)
            {
                total += appeals;
            }
        }

        return total;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Period, time);
        do
        {
            await pause.WaitAsync(stoppingToken);
            try
            {
                var reminded = await RunOnceAsync(stoppingToken);
                if (reminded > 0)
                {
                    LogReminded(logger, reminded);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFailed(logger, exception);
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    /// <summary>
    /// Logs the number of participants reminded.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The number.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Reminded {Count} participants of the deadlines of documents")]
    private static partial void LogReminded(ILogger logger, int count);

    /// <summary>
    /// Logs a failed round.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Reminding of the deadlines of documents failed; the next round tries again")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
