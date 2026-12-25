namespace ODC.Modules.People.Users.Queries.GetUser;

/// <summary>
/// The connection of an organization's identity system that created an account.
/// </summary>
/// <param name="ConnectionName">Its name.</param>
/// <param name="CreatedAt">When it created the account.</param>
/// <param name="IsKept">Whether it still keeps the account: what an administrator changes by hand it may change again.</param>
public sealed record ProvisionedByDto(string ConnectionName, DateTimeOffset CreatedAt, bool IsKept);
