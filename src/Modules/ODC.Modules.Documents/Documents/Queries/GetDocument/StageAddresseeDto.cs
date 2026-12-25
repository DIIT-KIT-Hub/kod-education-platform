using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Queries.GetDocument;

/// <summary>
/// A step of a stage addressed to a position or a group: any one of its people acts for all.
/// </summary>
/// <param name="Id">The step (<c>addressId</c> of the participants it led to).</param>
/// <param name="Kind">Whether it is a position or a group.</param>
/// <param name="Name">What it is called.</param>
/// <param name="Role">What the route asks.</param>
/// <param name="IsUnfilled">Whether the document waits for it and nobody can act on it.</param>
public sealed record StageAddresseeDto(Guid Id, RouteSourceKind Kind, string Name, ParticipantRole Role, bool IsUnfilled);
