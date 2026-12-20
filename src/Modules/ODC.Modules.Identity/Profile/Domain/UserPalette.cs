using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Identity.Profile.Domain;

/// <summary>
/// The colours a person chose for one theme of the interface, instead of the cabinet's own. They belong to the account, so
/// they follow the person to every organization and device; a theme without a row keeps the cabinet's colours. Only the four
/// colours the person picks are stored: the client derives every other shade from them.
/// </summary>
public sealed class UserPalette
{
    /// <summary>
    /// The length of a colour: <c>#rrggbb</c>.
    /// </summary>
    public const int ColorLength = 7;

    /// <summary>
    /// Initializes a new instance of the <see cref="UserPalette"/> class.
    /// </summary>
    /// <param name="userId">The account (a <see cref="User"/>).</param>
    /// <param name="theme">The theme.</param>
    public UserPalette(Guid userId, ColorTheme theme)
    {
        UserId = userId;
        Theme = theme;
    }

    /// <summary>
    /// Gets the account.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets the theme the colours are for.
    /// </summary>
    public ColorTheme Theme { get; private set; }

    /// <summary>
    /// Gets the colour of buttons, chosen items and the focus.
    /// </summary>
    public string Accent { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the background of the page.
    /// </summary>
    public string Background { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the background of cards, menus and fields.
    /// </summary>
    public string Surface { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the colour of the text.
    /// </summary>
    public string TextColor { get; private set; } = string.Empty;

    /// <summary>
    /// Sets the colours.
    /// </summary>
    /// <param name="accent">The colour of buttons, chosen items and the focus.</param>
    /// <param name="background">The background of the page.</param>
    /// <param name="surface">The background of cards, menus and fields.</param>
    /// <param name="text">The colour of the text.</param>
    public void SetColors(string accent, string background, string surface, string text)
    {
        // All four are read before any is set: a refused colour leaves the palette as it was.
        (Accent, Background, Surface, TextColor) = (Normalize(accent), Normalize(background), Normalize(surface), Normalize(text));
    }

    /// <summary>
    /// Reads a colour written as <c>#rrggbb</c>; nothing else is accepted, since the client puts it into its styles.
    /// </summary>
    /// <param name="color">The colour.</param>
    /// <returns>The colour in lower case.</returns>
    private static string Normalize(string? color)
        => color is { Length: ColorLength } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit)
            ? color.ToLowerInvariant()
            : throw new DomainException(Texts.T("Вкажіть колір у форматі #RRGGBB, наприклад #1f6feb."));
}
