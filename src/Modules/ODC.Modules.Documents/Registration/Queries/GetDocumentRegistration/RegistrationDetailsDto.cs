using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.GetDocumentRegistration;

/// <summary>
/// What a journal says of a document. A guest is told only the index and the day.
/// </summary>
/// <param name="Index">The registration index.</param>
/// <param name="RegisteredOn">The day of the registration.</param>
/// <param name="JournalId">The journal.</param>
/// <param name="JournalName">The name of the journal.</param>
/// <param name="Flow">The flow of the journal.</param>
/// <param name="Registrar">Who registered it, or <see langword="null"/> when the cabinet did as its route ended.</param>
/// <param name="CorrespondentId">The correspondent in the directory.</param>
/// <param name="CorrespondentName">The name of the correspondent or of the addressees.</param>
/// <param name="CorrespondentNumber">The number the correspondent gave it.</param>
/// <param name="CorrespondentDate">The date the correspondent gave it.</param>
/// <param name="Way">How it arrived or is sent.</param>
/// <param name="Summary">What it is about.</param>
/// <param name="SheetCount">How many sheets it has.</param>
/// <param name="AnnexCount">How many annexes came or go with it.</param>
public sealed record RegistrationDetailsDto(
    string Index,
    DateOnly RegisteredOn,
    Guid? JournalId = null,
    string? JournalName = null,
    DocumentFlow? Flow = null,
    UserRefDto? Registrar = null,
    Guid? CorrespondentId = null,
    string? CorrespondentName = null,
    string? CorrespondentNumber = null,
    DateOnly? CorrespondentDate = null,
    CorrespondenceWay? Way = null,
    string? Summary = null,
    int? SheetCount = null,
    int? AnnexCount = null);
