using System.Globalization;
using ODC.Platform.Infrastructure.Tenancy.Backups;

namespace ODC.Platform.UnitTests.Infrastructure.Tenancy;

/// <summary>
/// The times of the daily backups and the rules that keep them.
/// </summary>
public sealed class BackupScheduleTests
{
    [Theory]
    [InlineData("2026-12-24T23:59:59Z", "2026-12-24T00:00:00Z")]
    [InlineData("2026-12-25T00:00:00Z", "2026-12-25T00:00:00Z")]
    [InlineData("2026-07-10T12:00:00Z", "2026-07-09T23:00:00Z")]
    public void The_last_slot_is_the_hour_of_Kyiv_in_winter_and_in_summer(string now, string slot)
        => Assert.Equal(At(slot), BackupSchedule.LastSlot(At(now), 2));

    [Fact]
    public void An_hour_the_clocks_skip_in_spring_moves_to_the_next_one()
        => Assert.Equal(At("2026-03-29T01:00:00Z"), BackupSchedule.LastSlot(At("2026-03-29T12:00:00Z"), 3));

    [Fact]
    public void The_newest_of_each_of_the_last_days_weeks_and_months_is_kept()
    {
        var newest = At("2026-12-25T00:00:00Z");
        var backups = Enumerable.Range(0, 200).Select(day => newest.AddDays(-day)).ToList();

        var expired = BackupSchedule.FindExpired(backups, static b => b, new BackupScheduleOptions { KeepDaily = 7, KeepWeekly = 4, KeepMonthly = 6 });

        // Seven days (25 to 19 December), the Sundays 20, 13 and 6 beside this week, the last days of July to November.
        DateTimeOffset[] kept =
        [
            .. Enumerable.Range(0, 7).Select(day => newest.AddDays(-day)),
            At("2026-12-13T00:00:00Z"),
            At("2026-12-06T00:00:00Z"),
            At("2026-11-30T00:00:00Z"),
            At("2026-10-31T00:00:00Z"),
            At("2026-09-30T00:00:00Z"),
            At("2026-08-31T00:00:00Z"),
            At("2026-07-31T00:00:00Z"),
        ];
        Assert.Equal(kept, backups.Except(expired));
        Assert.Equal(expired.Order(), expired);
    }

    [Fact]
    public void A_pause_of_the_schedule_deletes_nothing_by_itself_and_the_newest_backup_always_stays()
    {
        DateTimeOffset[] old = [At("2024-01-02T00:00:00Z"), At("2024-01-03T00:00:00Z")];

        Assert.Empty(BackupSchedule.FindExpired(old, static b => b, new BackupScheduleOptions()));
        Assert.Equal([old[0]], BackupSchedule.FindExpired(old, static b => b, new BackupScheduleOptions { KeepDaily = 0, KeepWeekly = 0, KeepMonthly = 0 }));
    }

    /// <summary>
    /// Reads a moment.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The moment.</returns>
    private static DateTimeOffset At(string text) => DateTimeOffset.Parse(text, CultureInfo.InvariantCulture);
}
