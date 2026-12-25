namespace ODC.Platform.Infrastructure.Files;

/// <summary>
/// What a copy of the stored files did (<see cref="StorageCopy"/>).
/// </summary>
/// <param name="Copied">How many files were copied.</param>
/// <param name="Present">How many were there already, the same.</param>
/// <param name="Verified">How many were read back whole from both stores and are the same.</param>
/// <param name="Extra">Names only the target has: files deleted since an earlier copy, or somebody else's.</param>
/// <param name="Failures">What failed, by name.</param>
public sealed record StorageCopyReport(int Copied, int Present, int Verified, IReadOnlyList<string> Extra, IReadOnlyList<string> Failures);
