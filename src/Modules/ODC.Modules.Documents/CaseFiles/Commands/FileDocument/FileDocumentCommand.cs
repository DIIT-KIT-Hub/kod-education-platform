using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.CaseFiles.Commands.FileDocument;

/// <summary>
/// Files a finished document with its annexes into an open case, or moves it to another one.
/// </summary>
/// <param name="DocumentId">The main document.</param>
/// <param name="CaseFileId">The case.</param>
[RequirePermission(Permissions.Documents.KeepCaseFiles)]
public sealed record FileDocumentCommand(Guid DocumentId, Guid CaseFileId) : ICommand<Result>;
