namespace ODC.Modules.Identity.Profile.Queries.ListSignInLinks;

/// <summary>
/// A provider the person signs in with in place of the password.
/// </summary>
/// <param name="Provider">The provider's name in the links, which names the link in its address.</param>
/// <param name="Name">The name people see.</param>
/// <param name="IsDirectory">Whether it is a directory: the person's password is changed there, not in the cabinet.</param>
public sealed record SignInLinkDto(string Provider, string Name, bool IsDirectory);
