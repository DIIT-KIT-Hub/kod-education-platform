using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Search.Options;

/// <summary>
/// How the texts of the documents are kept indexed (section <c>Documents:Search</c>).
/// </summary>
public sealed class SearchOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Search";

    /// <summary>
    /// Gets or sets how often the server looks for files that are not indexed in every organization (a new file is read
    /// soon after it is saved).
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:10", "06:00:00")]
    public TimeSpan Period { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets how many files of an organization one round reads at most.
    /// </summary>
    [Range(1, 1000)]
    public int BatchSize { get; set; } = 50;

    /// <summary>
    /// Gets or sets the longest pause between two files: the indexing rests as long as the last file took, so it never takes
    /// more than half of a processor from the people at work.
    /// </summary>
    [Range(typeof(TimeSpan), "00:00:00", "00:01:00")]
    public TimeSpan LongestPause { get; set; } = TimeSpan.FromSeconds(5);
}
