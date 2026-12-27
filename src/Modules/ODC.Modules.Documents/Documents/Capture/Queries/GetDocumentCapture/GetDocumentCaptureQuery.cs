using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Capture.Queries.GetDocumentCapture;

/// <summary>
/// Reads the file of a saved document and proposes values for its card, to its author and to whoever registers it.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Recognize">Whether the words of a scan are to be recognized now.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record GetDocumentCaptureQuery(Guid Id, bool Recognize) : IQuery<Result<CaptureDto>>;
