using ODC.Modules.Identity.Auth.Ldap.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Auth.Ldap.Commands.CheckSignInDirectory;

/// <summary>
/// Checks the connection to a directory with the settings of the form. It sends a stored password out, so it needs a fresh
/// confirmation with a second factor like the change of the settings.
/// </summary>
/// <param name="ProviderId">The saved directory whose password is to be used when none is typed.</param>
/// <param name="Address">The address of the directory.</param>
/// <param name="BindDn">The name of the service account.</param>
/// <param name="Password">Its password, or nothing for the saved one.</param>
/// <param name="Directory">The base entry and the attribute.</param>
[RequirePermission(Permissions.Administration.AllOrganizations)]
[RequiresStepUp]
public sealed record CheckSignInDirectoryCommand(Guid? ProviderId, string Address, string BindDn, string? Password, DirectorySettings Directory) : ICommand<Result>;
