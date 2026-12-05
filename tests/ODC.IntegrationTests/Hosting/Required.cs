namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// A test that needs something of its environment (a PostgreSQL server, the PostgreSQL tools) skips without it on a
/// developer's machine, but fails on the build server (`CI=true`): a silent skip there would pass a run that never
/// tested what the step is for (the isolation of the organizations, the signature chain, the backups).
/// </summary>
internal static class Required
{
    /// <summary>
    /// Gets a value indicating whether the tests run on the build server.
    /// </summary>
    public static bool OnBuildServer => string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Skips the current test when something it needs is missing, or fails it on the build server.
    /// </summary>
    /// <param name="missing">Whether it is missing.</param>
    /// <param name="reason">What is missing and how to provide it.</param>
    public static void SkipWhen(bool missing, string reason)
    {
        if (missing && OnBuildServer)
        {
            Assert.Fail($"{reason} The build server must provide it.");
        }

        Assert.SkipWhen(missing, reason);
    }
}
