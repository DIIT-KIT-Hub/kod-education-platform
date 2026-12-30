using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.EndSession;

/// <summary>
/// The person ends one of their other sign-ins (OWASP ASVS 5.0 §7.5.2, review JWT-N1), after a fresh confirmation with a
/// second factor. Ending all the others at once (<see cref="SignOutEverywhere.SignOutEverywhereCommand"/>) asks for none on
/// purpose: it is what one does in a hurry against an intruder, and nothing may stand in its way. Whoever holds a stolen
/// session can therefore sign the owner out anyway, but not pick one device to do it unnoticed: this choice is made with
/// time at hand, so it can wait for the confirmation.
/// </summary>
/// <param name="Id">The sign-in to end.</param>
/// <param name="CurrentId">The sign-in of the request.</param>
[NoPermission("The person's own data: the handler ends only theirs.")]
[RequiresStepUp]
public sealed record EndSessionCommand(Guid Id, Guid CurrentId) : ICommand<Result>;
