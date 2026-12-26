using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Annulment.Dtos;

/// <summary>
/// Somebody whose consent annuls a completed document.
/// </summary>
/// <param name="Id">The person, or the invitation of somebody without an account.</param>
/// <param name="FullName">The name.</param>
/// <param name="Position">The position.</param>
/// <param name="Role">How they agree: whoever signed the document signs the act, whoever approved it approves the act.</param>
/// <param name="PhotoId">The photo.</param>
public sealed record AnnulmentPartyDto(Guid Id, string FullName, string? Position, ParticipantRole Role, Guid? PhotoId);
