using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Packages.Commands.RemoveAnnex;

/// <summary>
/// Removes an annex from a draft or a rejected document.
/// </summary>
/// <param name="DocumentId">The main document.</param>
/// <param name="AnnexId">The annex.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record RemoveAnnexCommand(Guid DocumentId, Guid AnnexId) : ICommand<Result>;
