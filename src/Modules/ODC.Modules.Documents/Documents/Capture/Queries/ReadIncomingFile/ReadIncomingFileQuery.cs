using ODC.Modules.Documents.Documents.Capture.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Capture.Queries.ReadIncomingFile;

/// <summary>
/// Reads a received file and proposes values for its registration.
/// </summary>
/// <param name="File">The file; it is not kept.</param>
/// <param name="Recognize">Whether the words of a scan are to be recognized now.</param>
[RequirePermission(Permissions.Documents.Register)]
public sealed record ReadIncomingFileQuery(FileUpload File, bool Recognize) : IQuery<Result<CaptureDto>>;
