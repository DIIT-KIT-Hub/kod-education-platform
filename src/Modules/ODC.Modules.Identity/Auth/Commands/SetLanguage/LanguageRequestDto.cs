using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Commands.SetLanguage;

/// <summary>
/// A change of the interface language.
/// </summary>
/// <param name="Language">The language code (<c>uk</c>, <c>en</c>).</param>
public sealed record LanguageRequestDto([Display(Name = "Мова інтерфейсу")][MaxLength(16)] string Language);
