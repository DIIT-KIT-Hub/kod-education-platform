using System.Globalization;
using Microsoft.Extensions.Options;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Web.Hosting;

/// <content>
/// The command that closes the cabinet for a maintenance and opens it again.
/// </content>
internal static partial class OperatorCommands
{
    /// <summary>
    /// Runs <c>maintenance</c>. It sends nothing to the running processes: each finds the change in the database within
    /// <c>Maintenance:RefreshSeconds</c>.
    /// </summary>
    /// <param name="services">The services of the command.</param>
    /// <param name="order">What was asked for.</param>
    /// <param name="output">Where the results go.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code: 1 when the change was refused.</returns>
    private static async Task<int> RunMaintenanceAsync(IServiceProvider services, MaintenanceOrder order, TextWriter output, TextWriter error, CancellationToken cancellationToken)
    {
        // The commands speak English, the refusals of the domain the language of their caller; this lasts until the method returns.
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Languages.CultureOf(Languages.English));
        var administration = services.GetRequiredService<MaintenanceAdministration>();
        if (order.Verb == MaintenanceOrder.Off)
        {
            var ended = await administration.EndAsync(null, null, cancellationToken);
            if (ended.Error is { } kept)
            {
                return await ReportRefusalAsync(kept, error, cancellationToken);
            }

            var what = ended.Value == MaintenanceOutcome.Cancelled ? "The planned maintenance is cancelled." : "The maintenance is ended.";
            await output.WriteLineAsync($"{what} {Delay(services)}".AsMemory(), cancellationToken);
            return 0;
        }

        var refusal = order.Verb switch
        {
            MaintenanceOrder.On => (await administration.ScheduleAsync(order.Plan!, null, cancellationToken)).Error,
            MaintenanceOrder.Until => (await administration.MoveEndAsync(order.EndsAt!.Value, cancellationToken)).Error,
            _ => null,
        };
        if (refusal is not null)
        {
            return await ReportRefusalAsync(refusal, error, cancellationToken);
        }

        var window = await administration.FindOpenAsync(cancellationToken);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        await output.WriteLineAsync(DescribeMaintenance(window, now).AsMemory(), cancellationToken);
        if (order.Verb != MaintenanceOrder.Status)
        {
            await output.WriteLineAsync(Delay(services).AsMemory(), cancellationToken);
        }

        return 0;
    }

    /// <summary>
    /// Says when the running processes learn of a change.
    /// </summary>
    /// <param name="services">The services of the command.</param>
    /// <returns>The sentence.</returns>
    private static string Delay(IServiceProvider services)
        => $"The running processes learn of it within {services.GetRequiredService<IOptions<MaintenanceOptions>>().Value.RefreshSeconds} s.";

    /// <summary>
    /// Describes the open window.
    /// </summary>
    /// <param name="window">The window, or nothing.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The text.</returns>
    private static string DescribeMaintenance(MaintenanceWindow? window, DateTimeOffset now)
    {
        if (window is null || window.HasLapsedAt(now))
        {
            return "No maintenance: the cabinet works as usual.";
        }

        var phase = window.PhaseAt(now) switch
        {
            MaintenancePhase.Announced => "announced, not begun",
            MaintenancePhase.ReadOnly => "the cabinet is read-only",
            MaintenancePhase.Full => "the cabinet is closed",
            _ => "planned, not announced yet",
        };
        var announced = window.HasBegunAt(now) ? string.Empty : $", announced from {MaintenanceOrder.Write(window.AnnouncedFrom)}";
        var ending = window.EndsAutomatically ? "ends by itself" : "ends by hand (maintenance off, or the administration's page)";
        var overrun = window.IsOverrunAt(now) ? " OVERRUN: the planned end has passed." : string.Empty;
        return $"Maintenance ({MaintenanceOrder.Write(window.Mode)}): {phase}; from {MaintenanceOrder.Write(window.StartsAt)} to {MaintenanceOrder.Write(window.EndsAt)} Kyiv time{announced}; {ending}.{overrun}";
    }

    /// <summary>
    /// Says why a change was refused.
    /// </summary>
    /// <param name="refusal">The refusal.</param>
    /// <param name="error">Where the failures go.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The exit code, 1.</returns>
    private static async Task<int> ReportRefusalAsync(Error refusal, TextWriter error, CancellationToken cancellationToken)
    {
        var text = refusal.Code == MaintenanceAdministration.ExistsCode
            ? "A maintenance is already open (see maintenance status): move its end with maintenance until, or end it with maintenance off."
            : refusal.Message;
        await error.WriteLineAsync(text.AsMemory(), cancellationToken);
        return 1;
    }
}
