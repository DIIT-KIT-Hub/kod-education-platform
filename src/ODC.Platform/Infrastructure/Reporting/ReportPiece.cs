namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// A part of a sheet broken into lines and ready to be laid.
/// </summary>
/// <param name="Lead">The height that must stay on the page of a heading above it.</param>
/// <param name="Lay">Lays it, given the height that must stay on its page under it.</param>
internal sealed record ReportPiece(double Lead, Action<double> Lay)
{
    /// <summary>
    /// A part with nothing in it.
    /// </summary>
    public static readonly ReportPiece Nothing = new(0, static _ => { });
}
