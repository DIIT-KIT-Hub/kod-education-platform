using System.Globalization;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Maintenance;

/// <summary>
/// The entries a maintenance leaves in the platform's audit trail.
/// </summary>
internal static class MaintenanceAudit
{
    /// <summary>
    /// The name of the entries' author when the operator acts at the server's console.
    /// </summary>
    public const string Operator = "maintenance";

    /// <summary>
    /// Describes a window for an entry: the mode, the times in Kyiv time and the way it ends. The messages are left out:
    /// the record of the changes holds them.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <returns>The details.</returns>
    public static string Describe(MaintenanceWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var mode = window.Mode == MaintenanceMode.Full ? "Повне закриття" : "Лише перегляд";
        var ending = window.EndsAutomatically ? "завершується автоматично" : "завершується вручну";
        return $"{mode}, з {Kyiv(window.StartsAt)} до {Kyiv(window.EndsAt)} за Києвом, {ending}";
    }

    /// <summary>
    /// Makes an entry nobody signed in is behind.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="action">What happened (<see cref="AuditActions"/>).</param>
    /// <param name="author">The operator (<see cref="Operator"/>), or nobody for the clock.</param>
    /// <param name="now">The moment.</param>
    /// <returns>The entry.</returns>
    public static AuditEntry Entry(MaintenanceWindow window, string action, string? author, DateTimeOffset now)
        => new(now, action, null, author, nameof(MaintenanceWindow), window.Id.ToString(), Describe(window), null);

    /// <summary>
    /// Writes a moment in Kyiv time, the same in every language.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The text.</returns>
    private static string Kyiv(DateTimeOffset moment)
        => TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
}
