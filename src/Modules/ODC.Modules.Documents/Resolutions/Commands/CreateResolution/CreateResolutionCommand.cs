using ODC.Modules.Documents.Resolutions.Services;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.CreateResolution;

/// <summary>
/// Writes a resolution on a document: a member whose position grants <c>documents.resolve</c> over its unit.
/// </summary>
/// <param name="DocumentId">The document.</param>
/// <param name="Draft">What is asked.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record CreateResolutionCommand(Guid DocumentId, ResolutionDraft Draft) : ICommand<Result<Guid>>;
