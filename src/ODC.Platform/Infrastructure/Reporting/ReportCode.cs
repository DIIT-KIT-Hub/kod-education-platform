namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A QR code with an address beside its explanation.
/// </summary>
/// <param name="Address">The address the code holds, printed under it too.</param>
/// <param name="Text">What it is for.</param>
public sealed record ReportCode(string Address, string Text) : ReportBlock;
