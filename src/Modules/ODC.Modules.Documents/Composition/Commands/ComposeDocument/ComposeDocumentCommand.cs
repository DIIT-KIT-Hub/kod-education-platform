using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Composition.Commands.ComposeDocument;

/// <summary>
/// Makes the file of a draft or a returned document from its template or its text, with the data the document has now.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.Create)]
public sealed record ComposeDocumentCommand(Guid Id) : ICommand<Result<DocumentFileInfoDto>>;
