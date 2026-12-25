namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// What a registrar writes of a document besides its index and date.
/// </summary>
/// <param name="CorrespondentId">The correspondent in the directory of counterparties, if it is there.</param>
/// <param name="CorrespondentName">The name of the correspondent (of an outgoing document: its addressees).</param>
/// <param name="CorrespondentNumber">The number the correspondent gave the document.</param>
/// <param name="CorrespondentDate">The date the correspondent gave it.</param>
/// <param name="Way">How it arrived or is sent.</param>
/// <param name="Summary">What it is about.</param>
/// <param name="SheetCount">How many sheets it has.</param>
/// <param name="AnnexCount">How many annexes came or go with it.</param>
public sealed record RegistrationFacts(
    Guid? CorrespondentId = null,
    string? CorrespondentName = null,
    string? CorrespondentNumber = null,
    DateOnly? CorrespondentDate = null,
    CorrespondenceWay? Way = null,
    string? Summary = null,
    int? SheetCount = null,
    int? AnnexCount = null);
