using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// A document that waits, or will wait, for the replaced person.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="RegistrationNumber">The registration number.</param>
/// <param name="Title">The title.</param>
/// <param name="Role">What the person is asked to do.</param>
/// <param name="DueAt">Their deadline, if their stage opened with one.</param>
/// <param name="Obstacle">Why this document stays as it is, or <see langword="null"/>.</param>
public sealed record ReassignableDocumentDto(Guid Id, string? RegistrationNumber, string Title, ParticipantRole Role, DateTimeOffset? DueAt, ReassignmentObstacle? Obstacle);
