using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Sso.Commands.DeleteSignInProvider;

/// <summary>
/// Deletes a provider with every link of an account to it; the accounts stay.
/// </summary>
/// <param name="Id">The provider.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record DeleteSignInProviderCommand(Guid Id) : ICommand<Result<Guid>>;
