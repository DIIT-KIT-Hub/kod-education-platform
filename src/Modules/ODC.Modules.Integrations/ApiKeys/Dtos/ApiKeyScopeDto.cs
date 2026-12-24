namespace ODC.Modules.Integrations.ApiKeys.Dtos;

/// <summary>
/// A permission an API key may use.
/// </summary>
/// <param name="Code">The permission.</param>
/// <param name="Title">Its name.</param>
/// <param name="Description">What it opens.</param>
public sealed record ApiKeyScopeDto(string Code, string Title, string Description);
