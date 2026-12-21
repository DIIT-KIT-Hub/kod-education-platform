using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.People.Users.Commands.SetUserStatus;

/// <summary>
/// Body of <c>PUT /api/v1/users/{id}/status</c>. The state must be named: one left out used to mean a block (review R4-A02).
/// </summary>
/// <param name="IsActive"><see langword="true"/> to activate, <see langword="false"/> to block the account.</param>
public sealed record UserStatusRequestDto([Display(Name = "Статус")][Required] bool? IsActive);
