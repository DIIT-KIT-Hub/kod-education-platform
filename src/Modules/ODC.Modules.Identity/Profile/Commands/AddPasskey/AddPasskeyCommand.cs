using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.AddPasskey;

/// <summary>
/// The request.
/// </summary>
/// <param name="Credential">The browser's answer as JSON.</param>
/// <param name="Name">The name the person gives it.</param>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record AddPasskeyCommand(string Credential, string Name) : ICommand<Result>;
