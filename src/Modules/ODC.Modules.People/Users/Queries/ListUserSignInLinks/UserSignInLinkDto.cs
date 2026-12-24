namespace ODC.Modules.People.Users.Queries.ListUserSignInLinks;

/// <summary>
/// A provider an account signs in with in place of the password.
/// </summary>
/// <param name="Provider">The provider's name in the links, which names the link in its address.</param>
/// <param name="Name">The name people see.</param>
public sealed record UserSignInLinkDto(string Provider, string Name);
