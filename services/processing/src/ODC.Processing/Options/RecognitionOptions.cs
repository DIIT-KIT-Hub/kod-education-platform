using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// The programs that read the words of scans (<c>Recognition</c>): Tesseract, and Poppler's two that turn the pages of a PDF
/// into pictures. One scan is read at a time, page by page.
/// </summary>
internal sealed class RecognitionOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Recognition";

    /// <summary>
    /// Gets or sets the path of Tesseract (<c>/usr/bin/tesseract</c>); without one no scan is read.
    /// </summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of Poppler's <c>pdftoppm</c>, which draws a page.
    /// </summary>
    public string RasterizerCommand { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of Poppler's <c>pdfinfo</c>, which counts the pages.
    /// </summary>
    public string PageCountCommand { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the path of <c>prlimit</c> (util-linux), which holds each of the programs to
    /// <see cref="MemoryMegabytes"/> and to the size of what it may write; empty: only the limits of the container hold them.
    /// </summary>
    public string LimiterCommand { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder of the trained data; empty: the one Tesseract was built with.
    /// </summary>
    public string DataFolder { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the languages, as Tesseract names them.
    /// </summary>
    [Required]
    [RegularExpression(@"^[a-z]{3}(_[a-z]+)*(\+[a-z]{3}(_[a-z]+)*){0,7}$", MatchTimeoutInMilliseconds = 1000)]
    public string Languages { get; set; } = "ukr+eng";

    /// <summary>
    /// Gets or sets the folder of the temporary files. The service makes a folder of its own in it and empties that one at
    /// every start.
    /// </summary>
    [Required]
    public string WorkFolder { get; set; } = "work";

    /// <summary>
    /// Gets or sets how many seconds one scan may take; what was read by then is the answer. With the waiting for a turn it
    /// stays below the time the cabinet waits (<c>Documents:Search:Recognition:TimeoutSeconds</c>, 180).
    /// </summary>
    [Range(10, 600)]
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// Gets or sets how many pages of a PDF are read; the others are left out.
    /// </summary>
    [Range(1, 500)]
    public int MaxPages { get; set; } = 50;

    /// <summary>
    /// Gets or sets how many scans may wait for the one being read.
    /// </summary>
    [Range(0, 64)]
    public int Waiting { get; set; } = 2;

    /// <summary>
    /// Gets or sets how much address space one of the programs may take (with <see cref="LimiterCommand"/>).
    /// </summary>
    [Range(128, 8192)]
    public int MemoryMegabytes { get; set; } = 768;

    /// <summary>
    /// Gets a value indicating whether every program is named.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Command) && !string.IsNullOrWhiteSpace(RasterizerCommand) && !string.IsNullOrWhiteSpace(PageCountCommand);
}
