using ODC.Platform.Shared.Text;

namespace ODC.Platform.Infrastructure.Tenancy.Backups;

/// <summary>
/// The times of the daily backups and which of them are kept. Pure functions.
/// </summary>
internal static class BackupSchedule
{
    /// <summary>
    /// The end of a scheduled backup's folder name: only such folders are ever deleted by the schedule.
    /// </summary>
    public const string FolderSuffix = "-scheduled";

    /// <summary>
    /// The last moment a daily backup was due.
    /// </summary>
    /// <param name="now">The moment.</param>
    /// <param name="hour">The hour of the day, Kyiv time.</param>
    /// <returns>The moment, not after <paramref name="now"/>.</returns>
    public static DateTimeOffset LastSlot(DateTimeOffset now, int hour)
    {
        var today = DayOf(now);
        var slot = MomentOf(today, hour);
        return slot <= now ? slot : MomentOf(today.AddDays(-1), hour);
    }

    /// <summary>
    /// The backups the rules no longer keep. The newest of each of the last days, weeks (from Monday) and months that have a
    /// backup is kept, so a schedule that stood still for a month deletes nothing because of the pause, and the newest one of all
    /// always stays.
    /// </summary>
    /// <typeparam name="T">What stands for a backup.</typeparam>
    /// <param name="backups">The backups of one target.</param>
    /// <param name="madeAt">When each was made.</param>
    /// <param name="rules">The rules.</param>
    /// <returns>Those to delete, oldest first.</returns>
    public static List<T> FindExpired<T>(IReadOnlyCollection<T> backups, Func<T, DateTimeOffset> madeAt, BackupScheduleOptions rules)
    {
        ArgumentNullException.ThrowIfNull(rules);
        var newestFirst = backups.OrderByDescending(madeAt).ToList();
        var kept = new HashSet<int>();
        KeepNewest(static day => day, rules.KeepDaily);
        KeepNewest(static day => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)), rules.KeepWeekly);
        KeepNewest(static day => new DateOnly(day.Year, day.Month, 1), rules.KeepMonthly);
        var expired = newestFirst.Where((_, index) => index > 0 && !kept.Contains(index)).ToList();
        expired.Reverse();
        return expired;

        // Keeps the newest backup of each of the last periods.
        void KeepNewest(Func<DateOnly, DateOnly> periodOf, int count)
        {
            var periods = new HashSet<DateOnly>();
            for (var index = 0; index < newestFirst.Count && periods.Count < count; index++)
            {
                if (periods.Add(periodOf(DayOf(madeAt(newestFirst[index])))))
                {
                    kept.Add(index);
                }
            }
        }
    }

    /// <summary>
    /// The Kyiv day of a moment.
    /// </summary>
    /// <param name="moment">The moment.</param>
    /// <returns>The day.</returns>
    private static DateOnly DayOf(DateTimeOffset moment) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(moment, KyivTime.Zone).DateTime);

    /// <summary>
    /// An hour of a Kyiv day. The hour the clocks skip in spring is the next one.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <param name="hour">The hour.</param>
    /// <returns>The moment in UTC.</returns>
    private static DateTimeOffset MomentOf(DateOnly day, int hour)
    {
        var local = day.ToDateTime(new TimeOnly(hour, 0), DateTimeKind.Unspecified);
        if (KyivTime.Zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(local, KyivTime.Zone.GetUtcOffset(local)).ToUniversalTime();
    }
}
