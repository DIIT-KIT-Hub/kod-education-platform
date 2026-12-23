using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Queries.ListSessions;

/// <summary>
/// The person's active sign-ins (OWASP ASVS 5.0 §7.5.2, review JWT-N1).
/// </summary>
/// <param name="CurrentId">The sign-in of the request.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record ListSessionsQuery(Guid CurrentId) : IQuery<Result<IReadOnlyList<ActiveSessionDto>>>;
