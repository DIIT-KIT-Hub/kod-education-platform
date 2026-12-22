using ODC.Platform.Shared.Identity;

namespace ODC.Testing.Cabinet;

/// <summary>
/// Answers whether the person confirmed lately that it is them: by default they did, so a test of a sensitive command needs
/// no confirmation; a test of the rule itself says they did not.
/// </summary>
internal sealed class ScriptedStepUp : IStepUp
{
    /// <summary>
    /// Gets or sets a value indicating whether the confirmation is fresh.
    /// </summary>
    public bool Confirmed { get; set; } = true;

    /// <inheritdoc />
    public Task<bool> IsConfirmedAsync(CancellationToken cancellationToken) => Task.FromResult(Confirmed);
}
