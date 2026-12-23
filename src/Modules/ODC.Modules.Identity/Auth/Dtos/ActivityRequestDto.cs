using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Auth.Dtos;

/// <summary>
/// The client's report that the person used the pointer or the keyboard.
/// </summary>
/// <param name="SecondsAgo">How many seconds ago that was. Required: one left out would arrive as "just now" and keep the
/// sign-in going without any activity (review SF-7).</param>
public sealed record ActivityRequestDto([Display(Name = "Час від останньої дії")][Required][Range(0, 86400)] int? SecondsAgo);
