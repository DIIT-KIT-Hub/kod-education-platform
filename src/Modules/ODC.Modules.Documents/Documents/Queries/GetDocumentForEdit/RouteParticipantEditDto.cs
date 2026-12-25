using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A place of a route opened in the editor: a person, a position or a group, or a person without an account.
/// </summary>
/// <param name="Person">The person as the pickers show them; <see langword="null"/> for anybody else.</param>
/// <param name="Role">What the route asks of them.</param>
/// <param name="Addressee">The position or the group; <see langword="null"/> for a person.</param>
/// <param name="Invitee">The person without an account; <see langword="null"/> for anybody else.</param>
public sealed record RouteParticipantEditDto(UserLookupItemDto? Person, ParticipantRole Role, RouteAddresseeDto? Addressee, InviteeEditDto? Invitee);
