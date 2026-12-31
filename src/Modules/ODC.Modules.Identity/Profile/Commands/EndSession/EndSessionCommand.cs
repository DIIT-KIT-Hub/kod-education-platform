using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.EndSession;

/// <summary>
/// The person ends one of their other sign-ins (OWASP ASVS 5.0 §7.5.2, review JWT-N1), after a fresh confirmation with a
/// second factor. Ending all the others at once (<see cref="SignOutEverywhere.SignOutEverywhereCommand"/>) asks for none on
/// purpose: it is what one does in a hurry against an intruder. Neither ends the sign-in of an earlier device from one the
/// account first used less than a day ago (<c>FreshSignIns</c>, 403 <c>fresh_sign_in</c>): whoever stole the password and a code
/// does not put the owner out, and an owner who lost the earlier device asks an administrator meanwhile (review R1-F02).
/// </summary>
/// <param name="Id">The sign-in to end.</param>
/// <param name="CurrentId">The sign-in of the request.</param>
[NoPermission("The person's own data: the handler ends only theirs.")]
[RequiresStepUp]
public sealed record EndSessionCommand(Guid Id, Guid CurrentId) : ICommand<Result>;
