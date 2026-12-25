namespace ODC.Modules.Documents.CaseFiles.Dtos;

/// <summary>
/// A legal hold in force.
/// </summary>
/// <param name="Id">The hold.</param>
/// <param name="CaseFileId">The case, when the hold is on a whole case.</param>
/// <param name="DocumentNumber">The registration number of the document, when it is on one.</param>
/// <param name="Reason">The reason.</param>
/// <param name="PlacedAt">When it was placed.</param>
/// <param name="PlacedByName">Who placed it.</param>
public sealed record LegalHoldDto(Guid Id, Guid? CaseFileId, string? DocumentNumber, string Reason, DateTimeOffset PlacedAt, string PlacedByName)
{
    /// <summary>
    /// The most holds shown at once.
    /// </summary>
    internal const int MaxListed = 100;
}
