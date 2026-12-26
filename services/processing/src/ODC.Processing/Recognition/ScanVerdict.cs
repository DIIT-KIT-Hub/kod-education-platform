namespace ODC.Processing.Recognition;

/// <summary>
/// What became of a scan.
/// </summary>
internal enum ScanVerdict
{
    /// <summary>
    /// Its words were read, though there may be none.
    /// </summary>
    Read,

    /// <summary>
    /// It is no image of an accepted format and no PDF that can be opened.
    /// </summary>
    NotReadable,

    /// <summary>
    /// It has too many pixels, or not one page was read in time.
    /// </summary>
    TooComplex,

    /// <summary>
    /// The programs gave nothing for any page.
    /// </summary>
    Failed,

    /// <summary>
    /// It got no turn, or the programs cannot be run now: it may be sent again.
    /// </summary>
    Busy,
}
