using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// The absent participant in whose place the current user may act on a document now.
/// </summary>
/// <param name="Person">The absent participant.</param>
/// <param name="Role">What the route asks of them.</param>
public sealed record ActingForDto(UserRefDto Person, ParticipantRole Role);
