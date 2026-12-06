namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// A change of the interface language.
/// </summary>
/// <param name="Language">The language code (<c>uk</c>, <c>en</c>).</param>
public sealed record LanguageRequestDto(string Language);
