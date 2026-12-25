using ODC.Modules.Documents.Documents.Contracts.Queries.ListContracts;
using ODC.Modules.Documents.Documents.Register.Dtos;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Contracts.Queries.ExportContracts;

/// <summary>
/// The contracts of the register the user sees, as a file. Not for guests.
/// </summary>
/// <param name="Filter">The filters and the sorting.</param>
/// <param name="Format">The file format.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ExportContractsQuery(ListContractsQuery Filter, RegisterFormat Format) : IQuery<Result<DownloadableFile>>;
