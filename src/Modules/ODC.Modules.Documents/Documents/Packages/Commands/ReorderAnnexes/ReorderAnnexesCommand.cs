using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Packages.Commands.ReorderAnnexes;

/// <summary>
/// Puts the annexes of a draft or a rejected document in another order.
/// </summary>
/// <param name="DocumentId">The main document.</param>
/// <param name="AnnexIds">Every annex, in the new order.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ReorderAnnexesCommand(Guid DocumentId, IReadOnlyList<Guid> AnnexIds) : ICommand<Result>;
