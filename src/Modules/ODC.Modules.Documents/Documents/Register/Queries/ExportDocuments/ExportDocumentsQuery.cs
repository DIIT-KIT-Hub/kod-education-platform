using ODC.Modules.Documents.Documents.Queries.ListDocuments;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Register.Queries.ExportDocuments;

/// <summary>
/// The documents of the register the user sees, as a file. Not for guests.
/// </summary>
/// <param name="Filter">The filters and the sorting of the register.</param>
/// <param name="Format">The file format.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ExportDocumentsQuery(ListDocumentsQuery Filter, RegisterFormat Format) : IQuery<Result<DownloadableFile>>;
