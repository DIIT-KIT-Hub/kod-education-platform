using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocumentForEdit;

/// <summary>
/// A person of a route opened in the editor.
/// </summary>
/// <param name="Person">The person as the pickers show them.</param>
/// <param name="Role">What the route asks of them.</param>
public sealed record RouteParticipantEditDto(UserLookupItemDto Person, ParticipantRole Role);
