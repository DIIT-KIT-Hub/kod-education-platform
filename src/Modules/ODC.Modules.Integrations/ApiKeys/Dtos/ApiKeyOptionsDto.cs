namespace ODC.Modules.Integrations.ApiKeys.Dtos;

/// <summary>
/// What the form of a new API key offers.
/// </summary>
/// <param name="Scopes">The permissions the person may give a key here: only those they hold.</param>
/// <param name="DefaultLifetimeDays">The life offered first, in days.</param>
/// <param name="LongestLifetimeDays">The longest life, in days.</param>
/// <param name="MaxPerPerson">How many keys in force one person may have.</param>
/// <param name="CanCreate">Whether the person works in this organization: only there a key of theirs works.</param>
public sealed record ApiKeyOptionsDto(IReadOnlyList<ApiKeyScopeDto> Scopes, int DefaultLifetimeDays, int LongestLifetimeDays, int MaxPerPerson, bool CanCreate);
