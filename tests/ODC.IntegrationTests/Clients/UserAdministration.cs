using ODC.Modules.People.Roles.Dtos;
using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Dtos;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.SharedKernel.Dtos;
using ODC.SharedKernel.Paging;

namespace ODC.IntegrationTests.Clients;

/// <summary>
/// User administration through the API (the administrator's forms).
/// </summary>
public static class UserAdministration
{
    /// <summary>
    /// Creates an account waiting for activation with one position.
    /// </summary>
    /// <param name="admin">A client allowed to manage users in that unit.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="unitCode">The code of the unit.</param>
    /// <param name="roleCode">The code of the role.</param>
    /// <param name="organization">The code of the unit's organization, or null for the client's default one.</param>
    /// <param name="taxNumber">The taxpayer number the administrator enters, or null.</param>
    /// <returns>The new user's identifier.</returns>
    public static async Task<Guid> CreateUserAsync(ApiClient admin, string email, string unitCode, string roleCode, string? organization = null, string? taxNumber = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        var units = await admin.GetAsync<List<UnitOptionDto>>(In(organization, "/api/v1/users/units"));
        var roles = await admin.GetAsync<List<RoleOptionDto>>(In(organization, "/api/v1/users/roles"));
        var unit = units.Single(u => u.Code == unitCode);
        var role = roles.Single(r => r.Code == roleCode);

        var created = await admin.PostAsync<UserIdResponseDto>(
            In(organization, "/api/v1/users"),
            new UserFormDto(email, "Тестовий", "Користувач", null, null, [new PositionInputDto(unit.Id, role.Id, "Працівник", IsPrimary: true)], [], [], taxNumber));
        return created.Id;
    }

    /// <summary>
    /// Changes a user the way the form does: from the card as it is now.
    /// </summary>
    /// <param name="admin">A client allowed to manage the user.</param>
    /// <param name="id">The user.</param>
    /// <param name="user">What the user becomes.</param>
    /// <param name="organization">The code of the organization, or null for the client's default one.</param>
    /// <returns>The answer.</returns>
    public static async Task<HttpResponseMessage> UpdateUserAsync(ApiClient admin, Guid id, UserFormDto user, string? organization = null)
    {
        ArgumentNullException.ThrowIfNull(admin);
        ArgumentNullException.ThrowIfNull(user);
        var path = In(organization, $"/api/v1/users/{id}");
        var card = await admin.GetAsync<UserDetailsDto>(path);
        return await admin.PutAsync(
            path,
            new UpdateUserRequestDto(user.Email, user.LastName, user.FirstName, user.MiddleName, user.PhoneNumber, user.Positions, user.GrantedPermissions, user.DeniedPermissions, card.Revision, user.TaxNumber));
    }

    /// <summary>
    /// Finds a user in the list the client may see.
    /// </summary>
    /// <param name="client">The client.</param>
    /// <param name="email">The e-mail.</param>
    /// <param name="organization">The code of the organization to look in, or null for the client's default one.</param>
    /// <returns>The list item, or null when the client does not see the user.</returns>
    public static async Task<UserListItemDto?> FindAsync(ApiClient client, string email, string? organization = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        var page = await client.GetAsync<PagedResult<UserListItemDto>>(In(organization, $"/api/v1/users?search={Uri.EscapeDataString(email)}"));
        return page.Items.SingleOrDefault(u => string.Equals(u.Email, email, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The address of an API path inside an organization (<c>/o/{code}/…</c>), or the path itself for the default one.
    /// </summary>
    /// <param name="organization">The organization's code, or null.</param>
    /// <param name="path">The API path.</param>
    /// <returns>The address.</returns>
    public static string In(string? organization, string path) => organization is null ? path : $"/o/{organization}{path}";
}
