namespace ODC.Modules.People.Users.Commands.CreateUser;

/// <summary>
/// The identifier of a created user.
/// </summary>
/// <param name="Id">The user identifier.</param>
public sealed record UserIdResponseDto(Guid Id);
