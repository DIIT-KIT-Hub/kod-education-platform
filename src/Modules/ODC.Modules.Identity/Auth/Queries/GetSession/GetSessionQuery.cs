using ODC.Modules.Identity.Auth.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Queries.GetSession;

/// <summary>
/// How long the sign-in of the request still lasts; asking does not prolong it.
/// </summary>
/// <param name="SignInId">The sign-in of the request.</param>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record GetSessionQuery(Guid SignInId) : IQuery<Result<SessionDto>>;
