namespace ODC.Modules.Identity.Profile.Dtos;

/// <summary>
/// The person's own colours of the interface: what the auth context tells the client at its start and the body of
/// <c>PUT /api/v1/profile/colors</c>, which replaces both palettes.
/// </summary>
/// <param name="Light">The colours of the light theme, or <see langword="null"/> for the cabinet's own.</param>
/// <param name="Dark">The colours of the dark theme, or <see langword="null"/> for the cabinet's own.</param>
public sealed record InterfaceColorsDto(PaletteDto? Light, PaletteDto? Dark);
