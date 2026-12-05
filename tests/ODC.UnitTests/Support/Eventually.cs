namespace ODC.UnitTests.Support;

/// <summary>
/// Waits for something that happens in the background (a hosted service, a queue, a file) instead of pausing and
/// hoping: the condition is checked at once and then again after growing pauses (10 ms up to 250 ms), and the test
/// fails with the description when the time is up. The integration tests have the same helper.
/// </summary>
public static class Eventually
{
    /// <summary>
    /// The longest pause between two checks.
    /// </summary>
    private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Waits until a condition holds.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="what">What is awaited, for the failure (e.g. "The queue drained").</param>
    /// <returns>A task that completes once the condition holds.</returns>
    public static Task UntilAsync(Func<bool> condition, TimeSpan timeout, string what)
    {
        ArgumentNullException.ThrowIfNull(condition);
        return UntilAsync(() => Task.FromResult(condition()), timeout, what);
    }

    /// <summary>
    /// Waits until an asynchronous condition holds.
    /// </summary>
    /// <param name="condition">The condition.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="what">What is awaited, for the failure.</param>
    /// <returns>A task that completes once the condition holds.</returns>
    public static async Task UntilAsync(Func<Task<bool>> condition, TimeSpan timeout, string what)
    {
        ArgumentNullException.ThrowIfNull(condition);
        await GetAsync(async () => await condition() ? string.Empty : null, timeout, what);
    }

    /// <summary>
    /// Waits until a probe finds something.
    /// </summary>
    /// <typeparam name="T">The type of what is found.</typeparam>
    /// <param name="probe">The probe: what it found, or null.</param>
    /// <param name="timeout">How long to wait.</param>
    /// <param name="what">What is awaited, for the failure.</param>
    /// <returns>What the probe found.</returns>
    public static async Task<T> GetAsync<T>(Func<Task<T?>> probe, TimeSpan timeout, string what)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(probe);
        var token = TestContext.Current.CancellationToken;
        var deadline = DateTime.UtcNow + timeout;
        var pause = TimeSpan.FromMilliseconds(10);
        while (true)
        {
            if (await probe() is { } found)
            {
                return found;
            }

            if (DateTime.UtcNow > deadline)
            {
                Assert.Fail($"{what}: not within {timeout.TotalSeconds:0.#} s.");
            }

            await Task.Delay(pause, token);
            pause = TimeSpan.FromTicks(Math.Min(pause.Ticks * 2, LongestPause.Ticks));
        }
    }
}
