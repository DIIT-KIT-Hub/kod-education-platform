namespace ODC.UnitTests.Support;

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

    /// <summary>
    /// Skips a test of real qualified signatures whose samples are not on this machine — or fails it when the build server
    /// decrypted samples of that kind from the repository's archive (<c>tools/SigningSamples/archive.mjs unpack</c> names
    /// them in <c>ODC_SIGNING_SAMPLES</c>, e.g. <c>signed,dstu</c>): with the key at hand the samples must be verified, not
    /// skipped. Without the key (a pull request from a fork, a developer without samples) the test skips with the reason.
    /// </summary>
    /// <param name="kind">The kind of samples: <c>signed</c> (the signing tool's matrix) or <c>dstu</c> (the ДСТУ sample).</param>
    /// <param name="reason">What is missing and how to make it.</param>
    public static void SkipWithoutSigningSamples(string kind, string reason)
    {
        var unpacked = (Environment.GetEnvironmentVariable("ODC_SIGNING_SAMPLES") ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (unpacked.Contains(kind, StringComparer.Ordinal))
        {
            Assert.Fail($"{reason} The build server unpacked samples of this kind ({kind}), so they must be here.");
        }

        Assert.Skip(reason);
    }
}
