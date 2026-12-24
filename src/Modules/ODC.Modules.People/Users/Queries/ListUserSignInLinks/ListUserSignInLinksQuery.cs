using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.People.Users.Queries.ListUserSignInLinks;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The account.</param>
[RequirePermission(Permissions.Users.Security)]
public sealed record ListUserSignInLinksQuery(Guid Id) : IQuery<Result<IReadOnlyList<UserSignInLinkDto>>>;
