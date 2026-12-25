using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Commands.VerifyCaseEvidence;

/// <summary>
/// The outcome of a verification of the evidence record of a case.
/// </summary>
/// <param name="IsValid">Whether the record proves that the files are those of the first stamp.</param>
/// <param name="Problem">What is wrong first.</param>
/// <param name="DocumentNumber">The registration number of the document whose file is damaged.</param>
/// <param name="CheckedAt">When it was verified.</param>
/// <param name="FileCount">How many files the record covers.</param>
/// <param name="Stamps">The stamps that verified, in the order of time.</param>
public sealed record CaseEvidenceCheckDto(
    bool IsValid,
    EvidenceProblem? Problem,
    string? DocumentNumber,
    DateTimeOffset CheckedAt,
    int FileCount,
    IReadOnlyList<EvidenceStampDto> Stamps);
