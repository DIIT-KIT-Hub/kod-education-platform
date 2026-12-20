namespace ODC.Modules.Identity.Profile.Queries.ListPasskeys;

/// <summary>
/// A passkey of the person's account.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="Name">The name the person gave it.</param>
/// <param name="IsSynced">Whether the person's password manager keeps it on several devices; else it lives on one device.</param>
/// <param name="CreatedAt">When it was added.</param>
/// <param name="LastUsedAt">When it last signed in, if it did.</param>
public sealed record PasskeyDto(Guid Id, string Name, bool IsSynced, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);
