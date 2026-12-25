using ODC.Modules.Documents.CaseFiles.Preservation.Dtos;

namespace ODC.Modules.Documents.CaseFiles.Preservation.Services;

/// <summary>
/// What a verification of the evidence record of a case found.
/// </summary>
/// <param name="Problem">What is wrong first, or <see langword="null"/> when the record proves its files.</param>
/// <param name="DocumentId">The document whose file is damaged, if one is.</param>
/// <param name="Stamps">The stamps verified before the problem, in the order of time.</param>
internal sealed record EvidenceVerification(EvidenceProblem? Problem, Guid? DocumentId, IReadOnlyList<EvidenceStampFound> Stamps);
