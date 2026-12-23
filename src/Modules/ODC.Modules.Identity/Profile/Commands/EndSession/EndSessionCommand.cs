using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.EndSession;

/// <summary>
/// The person ends one of their other sign-ins (OWASP ASVS 5.0 §7.5.2, review JWT-N1); a fresh confirmation with a second
/// factor comes first, so whoever holds a stolen session cannot sign the owner out one device after another.
/// </summary>
/// <param name="Id">The sign-in to end.</param>
/// <param name="CurrentId">The sign-in of the request.</param>
[NoPermission("The person's own data: the handler ends only theirs.")]
[RequiresStepUp]
public sealed record EndSessionCommand(Guid Id, Guid CurrentId) : ICommand<Result>;
