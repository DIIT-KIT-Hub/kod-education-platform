using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Registration.Queries.ExportJournal;

/// <summary>
/// The book of a journal as a file, in the order of the indexes.
/// </summary>
/// <param name="JournalId">The journal.</param>
/// <param name="Export">The filters and the format.</param>
[RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage)]
public sealed record ExportJournalQuery(Guid JournalId, JournalExportRequestDto Export) : IQuery<Result<DownloadableFile>>;
