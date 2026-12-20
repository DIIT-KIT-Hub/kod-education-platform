using ODC.Modules.Identity.Profile.Dtos;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Queries.GetColors;

/// <summary>
/// The request.
/// </summary>
[NoPermission("The person's own data: the handler reads only theirs.")]
public sealed record GetColorsQuery : IQuery<Result<InterfaceColorsDto>>;
