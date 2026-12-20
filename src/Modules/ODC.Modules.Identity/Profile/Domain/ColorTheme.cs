namespace ODC.Modules.Identity.Profile.Domain;

/// <summary>
/// The theme of the interface a palette belongs to: colours that suit a light page do not suit a dark one, so a person
/// keeps one palette for each.
/// </summary>
public enum ColorTheme
{
    /// <summary>
    /// The light theme.
    /// </summary>
    Light = 1,

    /// <summary>
    /// The dark theme.
    /// </summary>
    Dark = 2,
}
