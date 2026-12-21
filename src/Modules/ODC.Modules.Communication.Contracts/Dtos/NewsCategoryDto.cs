namespace ODC.Modules.Communication.Contracts.Dtos;

/// <summary>
/// A category of the cabinet's news (a row of <c>news_categories</c>).
/// </summary>
/// <param name="Code">The stable code the addresses and the requests use (<c>guide</c>).</param>
/// <param name="Name">The name in the interface language.</param>
public sealed record NewsCategoryDto(string Code, string Name);
