using ODC.Platform.Shared.Domain.Maintenance;
using ODC.SharedKernel.Domain;

namespace ODC.Platform.UnitTests.Shared;

/// <summary>
/// The rules of a maintenance window: where the cabinet stands at every moment, what may change once it began and how it ends.
/// </summary>
public sealed class MaintenanceWindowTests
{
    /// <summary>
    /// The longest window of the tests.
    /// </summary>
    private static readonly TimeSpan Longest = TimeSpan.FromHours(72);

    /// <summary>
    /// The moment the windows are planned.
    /// </summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(MaintenanceMode.ReadOnly, MaintenancePhase.ReadOnly)]
    [InlineData(MaintenanceMode.Full, MaintenancePhase.Full)]
    public void The_phase_follows_the_clock(MaintenanceMode mode, MaintenancePhase closed)
    {
        var window = Plan(mode);

        Assert.Equal(MaintenancePhase.None, window.PhaseAt(window.AnnouncedFrom.AddTicks(-1)));
        Assert.Equal(MaintenancePhase.Announced, window.PhaseAt(window.AnnouncedFrom));
        Assert.Equal(MaintenancePhase.Announced, window.PhaseAt(window.StartsAt.AddTicks(-1)));
        Assert.Equal(closed, window.PhaseAt(window.StartsAt));
        Assert.Equal(closed, window.PhaseAt(window.EndsAt.AddTicks(-1)));
    }

    [Fact]
    public void After_its_planned_end_a_window_goes_on_unless_it_ends_by_itself()
    {
        var byHand = Plan();
        var byItself = Plan(endsAutomatically: true);

        Assert.Equal(MaintenancePhase.Full, byHand.PhaseAt(byHand.EndsAt.AddDays(1)));
        Assert.False(byHand.IsOverrunAt(byHand.EndsAt.AddTicks(-1)));
        Assert.True(byHand.IsOverrunAt(byHand.EndsAt));
        Assert.False(byHand.HasLapsedAt(byHand.EndsAt));

        Assert.Equal(MaintenancePhase.None, byItself.PhaseAt(byItself.EndsAt));
        Assert.True(byItself.HasLapsedAt(byItself.EndsAt));
        Assert.False(byItself.IsOverrunAt(byItself.EndsAt));
    }

    [Fact]
    public void A_start_in_the_past_is_now_and_an_announcement_is_never_after_the_start()
    {
        var window = new MaintenanceWindow(MaintenanceMode.Full, Now.AddHours(-1), Now.AddHours(1), Now.AddHours(5), false, null, null, null, Now, Longest);

        Assert.Equal((Now, Now), (window.StartsAt, window.AnnouncedFrom));
        Assert.Equal(1, window.Revision);
    }

    [Fact]
    public void Impossible_times_are_refused()
    {
        Assert.Throws<DomainException>(() => Window(Now.AddHours(2), Now.AddHours(2)));
        Assert.Throws<DomainException>(() => Window(Now.AddHours(-2), Now.AddHours(-1)));
        Assert.Throws<DomainException>(() => Window(Now, Now.Add(Longest).AddTicks(1)));
        Assert.Throws<DomainException>(() => Plan((MaintenanceMode)7));
        Assert.Equal(Now.Add(Longest), Window(Now, Now.Add(Longest)).EndsAt);
    }

    [Fact]
    public void Before_the_start_everything_changes_and_after_it_the_start_and_the_announcement_stand()
    {
        var window = Plan();
        window.Change(MaintenanceMode.ReadOnly, Now.AddHours(4), Now.AddHours(5), Now.AddHours(3), true, "Оновлення", "Update", Now, Longest);

        Assert.Equal((Now.AddHours(4), Now.AddHours(5), Now.AddHours(3)), (window.StartsAt, window.EndsAt, window.AnnouncedFrom));
        Assert.Equal((MaintenanceMode.ReadOnly, true, "Оновлення", "Update", 2), (window.Mode, window.EndsAutomatically, window.MessageUk, window.MessageEn, window.Revision));

        var begun = window.StartsAt.AddMinutes(1);
        window.Change(MaintenanceMode.Full, Now.AddHours(10), Now.AddHours(6), Now.AddHours(9), false, null, null, begun, Longest);

        Assert.Equal((Now.AddHours(4), Now.AddHours(6), Now.AddHours(3)), (window.StartsAt, window.EndsAt, window.AnnouncedFrom));
        Assert.Equal((MaintenanceMode.Full, 3), (window.Mode, window.Revision));
    }

    [Fact]
    public void Moving_the_end_changes_nothing_else()
    {
        var window = Plan();

        window.MoveEnd(Now.AddHours(8), Now, Longest);

        Assert.Equal((Now.AddHours(2), Now.AddHours(8), Now.AddHours(1)), (window.StartsAt, window.EndsAt, window.AnnouncedFrom));
    }

    [Fact]
    public void A_window_ended_before_its_start_is_cancelled_and_after_it_completed()
    {
        var early = Plan();
        var late = Plan();
        var administrator = Guid.NewGuid();

        Assert.Equal(MaintenanceOutcome.Cancelled, early.End(early.StartsAt.AddTicks(-1), administrator));
        Assert.Equal(MaintenanceOutcome.Completed, late.End(late.StartsAt, null));

        Assert.Equal((false, MaintenanceOutcome.Cancelled, administrator), (early.IsOpen, early.Outcome, early.EndedById));
        Assert.Equal((false, late.StartsAt), (late.IsOpen, late.EndedAt));
        Assert.Equal(MaintenancePhase.None, late.PhaseAt(late.StartsAt));
        Assert.Throws<DomainException>(() => late.End(late.StartsAt, null));
        Assert.Throws<DomainException>(() => late.MoveEnd(Now.AddHours(9), Now, Longest));
    }

    [Fact]
    public void The_clock_ends_only_a_window_that_ends_by_itself_at_its_planned_end()
    {
        var byHand = Plan();
        var byItself = Plan(endsAutomatically: true);

        Assert.False(byHand.Settle(byHand.EndsAt.AddDays(1)));
        Assert.False(byItself.Settle(byItself.EndsAt.AddTicks(-1)));
        Assert.True(byItself.Settle(byItself.EndsAt.AddMinutes(5)));
        Assert.False(byItself.Settle(byItself.EndsAt.AddMinutes(6)));

        Assert.Equal((byItself.EndsAt, MaintenanceOutcome.Completed, (Guid?)null), (byItself.EndedAt, byItself.Outcome, byItself.EndedById));
    }

    [Fact]
    public void The_start_is_noted_once_and_not_before_it()
    {
        var window = Plan();

        Assert.False(window.NoteStart(window.StartsAt.AddTicks(-1)));
        Assert.True(window.NoteStart(window.StartsAt));
        Assert.False(window.NoteStart(window.StartsAt.AddMinutes(1)));
        Assert.Equal(window.StartsAt, window.StartNotedAt);
    }

    /// <summary>
    /// A window announced in an hour that lasts from two hours to three hours from now.
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <param name="endsAutomatically">Whether it ends by itself.</param>
    /// <returns>The window.</returns>
    private static MaintenanceWindow Plan(MaintenanceMode mode = MaintenanceMode.Full, bool endsAutomatically = false)
        => new(mode, Now.AddHours(2), Now.AddHours(3), Now.AddHours(1), endsAutomatically, null, null, null, Now, Longest);

    /// <summary>
    /// A window between two moments.
    /// </summary>
    /// <param name="startsAt">The start.</param>
    /// <param name="endsAt">The end.</param>
    /// <returns>The window.</returns>
    private static MaintenanceWindow Window(DateTimeOffset startsAt, DateTimeOffset endsAt)
        => new(MaintenanceMode.Full, startsAt, endsAt, Now, false, null, null, null, Now, Longest);
}
