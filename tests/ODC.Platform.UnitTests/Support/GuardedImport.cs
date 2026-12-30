namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// An import that asks for a fresh confirmation of the second factor.
/// </summary>
/// <param name="script">What the test told the jobs to do.</param>
/// <param name="services">The services of the unit of work.</param>
internal sealed class GuardedImport(JobScript script, IServiceProvider services) : ScriptedImport(script, services)
{
    /// <inheritdoc/>
    public override bool RequiresStepUp => true;
}
