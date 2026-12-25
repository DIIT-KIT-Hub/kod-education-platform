using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Composition.Options;

/// <summary>
/// The program that makes a PDF of a filled template (<c>Documents:Conversion</c>): LibreOffice, installed by the operator
/// and run without a window. Without it a document made from a template is a .docx file.
/// </summary>
public sealed class ConversionOptions
{
    /// <summary>
    /// The configuration section.
    /// </summary>
    public const string SectionName = "Documents:Conversion";

    /// <summary>
    /// Gets or sets the path of the program (<c>/usr/bin/soffice</c>); empty: documents stay .docx.
    /// </summary>
    public string Command { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the folder of the files being converted, relative to the application's folder. Each conversion has a
    /// folder of its own there, deleted at once.
    /// </summary>
    [Required]
    public string WorkFolder { get; set; } = "App_Data/conversion";

    /// <summary>
    /// Gets or sets how many seconds a conversion may take.
    /// </summary>
    [Range(5, 600)]
    public int TimeoutSeconds { get; set; } = 60;

    /// <summary>
    /// Gets or sets how many documents the server makes at once.
    /// </summary>
    [Range(1, 16)]
    public int Concurrent { get; set; } = 2;

    /// <summary>
    /// Gets a value indicating whether the operator named a program.
    /// </summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Command);
}
