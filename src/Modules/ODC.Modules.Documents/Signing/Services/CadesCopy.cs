namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A long-term copy that was checked.
/// </summary>
/// <param name="Addition">What it holds beside the original.</param>
/// <param name="Stamps">The new archive time-stamps, in the order of the signers.</param>
internal sealed record CadesCopy(CmsAddition Addition, IReadOnlyList<CadesCopyStamp> Stamps);
