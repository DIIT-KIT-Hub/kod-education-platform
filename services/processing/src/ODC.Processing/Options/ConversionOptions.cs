using System.ComponentModel.DataAnnotations;

namespace ODC.Processing.Options;

/// <summary>
/// The program that makes the PDFs (<c>Conversion</c>). One runs at a time.
/// </summary>
internal sealed class ConversionOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Conversion";

    /// <summary>
    /// Gets or sets the path of LibreOffice (<c>/usr/bin/soffice</c>); without one every conversion fails.
    /// </summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder of the temporary files. The service makes a folder of its own in it and empties that one at
    /// every start.
    /// </summary>
    [Required]
    public string WorkFolder { get; set; } = "work";

    /// <summary>
    /// Gets or sets how many seconds a conversion may take. With the waiting for a turn it stays below the time the cabinet
    /// waits for an answer (<c>Processing:TimeoutSeconds</c>, 60).
    /// </summary>
    [Range(5, 600)]
    public int TimeoutSeconds { get; set; } = 40;

    /// <summary>
    /// Gets or sets how many conversions may wait for the one under way.
    /// </summary>
    [Range(0, 64)]
    public int Waiting { get; set; } = 2;
}
