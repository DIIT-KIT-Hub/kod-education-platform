using ODC.SharedKernel.Paging;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// A page of the current user's signed files and the space they take.
/// </summary>
/// <param name="Files">The page.</param>
/// <param name="UsedBytes">The bytes all the user's signed files take here.</param>
/// <param name="QuotaBytes">The bytes the user may keep here.</param>
public sealed record SignedFilesDto(PagedResult<SignedFileDto> Files, long UsedBytes, long QuotaBytes);
