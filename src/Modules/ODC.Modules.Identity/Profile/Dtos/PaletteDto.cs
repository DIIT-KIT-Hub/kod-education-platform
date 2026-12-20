using System.ComponentModel.DataAnnotations;
using ODC.Modules.Identity.Profile.Domain;

namespace ODC.Modules.Identity.Profile.Dtos;

/// <summary>
/// The colours of one theme, each as <c>#rrggbb</c>; the client derives every other shade from them.
/// </summary>
/// <param name="Accent">The colour of buttons, chosen items and the focus.</param>
/// <param name="Background">The background of the page.</param>
/// <param name="Surface">The background of cards, menus and fields.</param>
/// <param name="Text">The colour of the text.</param>
public sealed record PaletteDto(
    [Display(Name = "Основний колір")][Required][MaxLength(UserPalette.ColorLength)] string Accent,
    [Display(Name = "Тло сторінки")][Required][MaxLength(UserPalette.ColorLength)] string Background,
    [Display(Name = "Тло карток")][Required][MaxLength(UserPalette.ColorLength)] string Surface,
    [Display(Name = "Колір тексту")][Required][MaxLength(UserPalette.ColorLength)] string Text);
