using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Documents.Documents.Annulment.Options;

/// <summary>
/// The annulment of documents by agreement of their parties (section <c>Documents:Annulment</c>).
/// </summary>
public sealed class AnnulmentOptions
{
    /// <summary>
    /// The configuration section name.
    /// </summary>
    public const string SectionName = "Documents:Annulment";

    /// <summary>
    /// Gets or sets how many acts of annulment one document may ever have: every one asks all of its parties.
    /// </summary>
    [Range(1, 100)]
    public int AttemptsPerDocument { get; set; } = 5;
}
