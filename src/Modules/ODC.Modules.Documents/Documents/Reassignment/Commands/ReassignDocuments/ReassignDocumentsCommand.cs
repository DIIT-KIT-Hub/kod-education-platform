using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Reassignment.Commands.ReassignDocuments;

/// <summary>
/// Puts one person in place of another on every route that still waits for the latter.
/// </summary>
/// <param name="FromId">Who is replaced.</param>
/// <param name="ToId">Who is asked instead.</param>
[RequirePermission(Permissions.Documents.Manage)]
[RequiresStepUp]
public sealed record ReassignDocumentsCommand(Guid FromId, Guid ToId) : ICommand<Result<ReassignmentResultDto>>;
