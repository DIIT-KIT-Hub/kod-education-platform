namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// Why the deadline of a request for information is extended: the law on access to public information (No. 2939-VI, article 20,
/// part 4; checked 2026-12-26) names these two grounds alone.
/// </summary>
public enum RequestExtensionGround
{
    /// <summary>The request asks for a large volume of information.</summary>
    LargeVolume,

    /// <summary>The information has to be searched for in a considerable amount of data.</summary>
    SearchInManyData,
}
