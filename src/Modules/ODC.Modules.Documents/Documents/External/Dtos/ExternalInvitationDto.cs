using ODC.Modules.Documents.Documents.External.Domain;

namespace ODC.Modules.Documents.Documents.External.Dtos;

/// <summary>
/// The invitation of a person without an account, as the card shows it.
/// </summary>
/// <param name="Id">The invitation.</param>
/// <param name="State">Where it stands.</param>
/// <param name="ExpiresAt">When it ends by itself.</param>
/// <param name="LetterAt">When the last letter went to the queue.</param>
/// <param name="CanResend">Whether the reader may send a new code now.</param>
/// <param name="CanRevoke">Whether the reader may end it.</param>
public sealed record ExternalInvitationDto(Guid Id, ExternalInvitationState State, DateTimeOffset ExpiresAt, DateTimeOffset? LetterAt, bool CanResend, bool CanRevoke);
