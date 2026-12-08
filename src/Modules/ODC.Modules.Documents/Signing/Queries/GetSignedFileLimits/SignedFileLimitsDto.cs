namespace ODC.Modules.Documents.Signing.Queries.GetSignedFileLimits;

/// <summary>
/// The limits of keeping a copy of a signature made with the file signing tool.
/// </summary>
/// <param name="UsedBytes">The bytes the user keeps here (and holds in saves under way).</param>
/// <param name="QuotaBytes">The bytes the user may keep here.</param>
/// <param name="MaxFilesBytes">The most bytes the signed files of one save may take together.</param>
/// <param name="MaxSignatureBytes">The largest signature file of one save.</param>
/// <param name="MaxFiles">The most files one signature kept here may cover.</param>
public sealed record SignedFileLimitsDto(long UsedBytes, long QuotaBytes, long MaxFilesBytes, long MaxSignatureBytes, int MaxFiles);
