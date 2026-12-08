namespace ODC.SharedKernel.Domain;

/// <summary>
/// Waits that double with every round, computed without overflow: a first wait of any length and any number of
/// doublings give at most the longest wait (a shift of the ticks would wrap around and end the wait instead).
/// </summary>
public static class Backoff
{
    /// <summary>
    /// The first wait doubled a number of times, never longer than the longest wait.
    /// </summary>
    /// <param name="first">The first wait (zero or more).</param>
    /// <param name="doublings">How many times it doubles (a negative number counts as none).</param>
    /// <param name="longest">The longest wait (zero or more).</param>
    /// <returns>The wait.</returns>
    public static TimeSpan Doubling(TimeSpan first, int doublings, TimeSpan longest)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(first, TimeSpan.Zero);
        ArgumentOutOfRangeException.ThrowIfLessThan(longest, TimeSpan.Zero);
        var ticks = Math.Min(first.Ticks, longest.Ticks);

        // Each doubling stops at the longest wait; at most 63 of them can matter for a positive 64-bit number.
        for (var round = 0; round < Math.Min(doublings, 63) && ticks < longest.Ticks; round++)
        {
            ticks = ticks > longest.Ticks / 2 ? longest.Ticks : ticks * 2;
        }

        return TimeSpan.FromTicks(ticks);
    }
}
