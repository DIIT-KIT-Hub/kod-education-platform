using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// The request.
/// </summary>
/// <param name="Id">The document.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentQuery(Guid Id) : IQuery<Result<DocumentDetailsDto>>
{
    /// <summary>
    /// Gets a value indicating whether the document is read by a program for its owner, not opened by the person: the
    /// notifications about it stay unread.
    /// </summary>
    public bool IsQuiet { get; init; }
}
