namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Somebody who may act for an absent participant a document waits for.
/// </summary>
/// <param name="ParticipantId">The absent participant.</param>
/// <param name="SubstituteId">Their substitute.</param>
public sealed record DocumentSubstituteDto(Guid ParticipantId, Guid SubstituteId);
