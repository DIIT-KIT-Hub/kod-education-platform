using ODC.Modules.Documents.Resolutions.Services;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.DelegateResolution;

/// <summary>
/// Hands a part of a resolution on: its responsible person writes one under it.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="Draft">What is asked.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record DelegateResolutionCommand(Guid Id, ResolutionDraft Draft) : ICommand<Result<Guid>>;
