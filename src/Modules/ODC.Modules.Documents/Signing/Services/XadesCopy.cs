namespace ODC.Modules.Documents.Signing.Services;

/// <summary>
/// A long-term copy of a file with XAdES signatures that was checked.
/// </summary>
/// <param name="Addition">What it holds beside the original.</param>
/// <param name="Stamps">The new archive time-stamps, in the order of the signatures.</param>
internal sealed record XadesCopy(XadesAddition Addition, IReadOnlyList<CadesCopyStamp> Stamps);
