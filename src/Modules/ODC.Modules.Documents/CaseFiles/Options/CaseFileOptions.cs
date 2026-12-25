using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.CaseFiles.Options;

/// <summary>
/// The background work of the cases (section <c>Documents:CaseFiles</c>).
/// </summary>
public sealed class CaseFileOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:CaseFiles";

    /// <summary>
    /// Gets or sets how often the server looks for acts whose execution was cut off. An execution just begun is carried out at
    /// once.
    /// </summary>
    [Range(typeof(TimeSpan), "00:01:00", "06:00:00")]
    public TimeSpan ExecutionPeriod { get; set; } = TimeSpan.FromMinutes(5);
}
