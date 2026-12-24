using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Views.Commands.RecordDocumentView;

/// <summary>
/// The current user opened the card of a document.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record RecordDocumentViewCommand(Guid Id) : ICommand<Result>;
