using ODC.Modules.Identity.Profile.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.UpdateColors;

/// <summary>
/// The request.
/// </summary>
/// <param name="Colors">The palettes; a theme without one goes back to the cabinet's colours.</param>
[NoPermission("The person's own data: the handler changes only theirs.")]
public sealed record UpdateColorsCommand(InterfaceColorsDto Colors) : ICommand<Result>;
