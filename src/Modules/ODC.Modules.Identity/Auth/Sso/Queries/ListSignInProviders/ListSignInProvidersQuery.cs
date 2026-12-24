using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Queries.ListSignInProviders;

/// <summary>
/// The providers as the platform's administrator sets them up.
/// </summary>
[RequirePermission(Permissions.Administration.AllOrganizations)]
public sealed record ListSignInProvidersQuery : IQuery<SignInProvidersDto>;
