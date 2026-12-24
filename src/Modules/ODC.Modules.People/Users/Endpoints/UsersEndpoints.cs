using ODC.Modules.People.Users.Commands.CreateUser;
using ODC.Modules.People.Users.Commands.RemoveUserSignInLink;
using ODC.Modules.People.Users.Commands.ResetUserAuthenticator;
using ODC.Modules.People.Users.Commands.ResetUserPassword;
using ODC.Modules.People.Users.Commands.RevokeUserSessions;
using ODC.Modules.People.Users.Commands.SendUserInvitation;
using ODC.Modules.People.Users.Commands.SetUserStatus;
using ODC.Modules.People.Users.Commands.UnlockUser;
using ODC.Modules.People.Users.Commands.UpdateUser;
using ODC.Modules.People.Users.Queries.GetUser;
using ODC.Modules.People.Users.Queries.ListUserRoles;
using ODC.Modules.People.Users.Queries.ListUsers;
using ODC.Modules.People.Users.Queries.ListUserSignInLinks;
using ODC.Modules.People.Users.Queries.ListUserUnits;
using ODC.Platform.Endpoints;
using ODC.SharedKernel.Access;

namespace ODC.Modules.People.Users.Endpoints;

/// <summary>
/// The people of the organization: their cards, positions and the security of their accounts.
/// </summary>
internal static class UsersEndpoints
{
    /// <summary>
    /// Maps <c>/api/v1/users</c>: every address of the group with what they share.
    /// </summary>
    /// <param name="endpoints">The secure addresses of the modules.</param>
    public static void MapUsers(this IEndpointRouteBuilder endpoints)
        => endpoints.MapGroup($"{ApiRoutes.Root}/users")
            .WithTags("Users")
            .RequirePermission(Permissions.Users.View)
            .MapEndpoint<ListUsersEndpoint>()
            .MapEndpoint<SearchUsersEndpoint>()
            .MapEndpoint<ListUserUnitsEndpoint>()
            .MapEndpoint<ListUserRolesEndpoint>()
            .MapEndpoint<GetUserEndpoint>()
            .MapEndpoint<CreateUserEndpoint>()
            .MapEndpoint<UpdateUserEndpoint>()
            .MapEndpoint<SetUserStatusEndpoint>()
            .MapEndpoint<SendUserInvitationEndpoint>()
            .MapEndpoint<ResetUserPasswordEndpoint>()
            .MapEndpoint<ResetUserAuthenticatorEndpoint>()
            .MapEndpoint<RevokeUserSessionsEndpoint>()
            .MapEndpoint<UnlockUserEndpoint>()
            .MapEndpoint<ListUserSignInLinksEndpoint>()
            .MapEndpoint<RemoveUserSignInLinkEndpoint>();
}
