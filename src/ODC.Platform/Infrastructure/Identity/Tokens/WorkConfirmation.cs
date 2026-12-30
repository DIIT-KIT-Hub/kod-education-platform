namespace ODC.Platform.Infrastructure.Identity.Tokens;

/// <summary>
/// Whether the person confirmed with the second factor what a job does for them: the worker has no sign-in to ask, so the
/// answer comes with the sealed order or confirmation. Only <see cref="Tenancy.Across.OrganizationScopes"/> sets it, in the
/// scopes of that very work; in a request it says nothing and <see cref="StepUp"/> asks the sign-in.
/// </summary>
internal sealed class WorkConfirmation
{
    /// <summary>
    /// Gets a value indicating whether the work was confirmed.
    /// </summary>
    public bool IsConfirmed { get; private set; }

    /// <summary>
    /// Says that the work of this scope was confirmed by its person.
    /// </summary>
    public void Confirm() => IsConfirmed = true;
}
