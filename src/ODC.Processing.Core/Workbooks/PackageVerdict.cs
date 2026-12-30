namespace ODC.Processing.Core.Workbooks;

/// <summary>
/// What the check of an office package comes to (<see cref="WorkbookGuard"/>).
/// </summary>
public enum PackageVerdict
{
    /// <summary>
    /// It may be opened.
    /// </summary>
    Sound,

    /// <summary>
    /// It is no ZIP, or a damaged one.
    /// </summary>
    Unreadable,

    /// <summary>
    /// It has too many parts, or unpacks into too much.
    /// </summary>
    TooLarge,
}
