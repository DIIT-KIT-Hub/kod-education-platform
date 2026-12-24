using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSsoProviders;

/// <summary>
/// The providers people may sign in with.
/// </summary>
[NoPermission("A step of the sign-in or of the own account.")]
public sealed record ListSsoProvidersQuery : IQuery<IReadOnlyList<SsoProviderDto>>;
