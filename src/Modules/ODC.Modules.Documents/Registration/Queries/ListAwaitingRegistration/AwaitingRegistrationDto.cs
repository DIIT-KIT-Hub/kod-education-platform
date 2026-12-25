using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Queries.ListAwaitingRegistration;

/// <summary>
/// A document whose route is over and that has no number yet.
/// </summary>
/// <param name="Id">The document.</param>
/// <param name="Title">The title.</param>
/// <param name="TypeName">The name of its type.</param>
/// <param name="UnitName">The name of its unit.</param>
/// <param name="Flow">Its flow.</param>
/// <param name="CompletedAt">When its route ended.</param>
public sealed record AwaitingRegistrationDto(Guid Id, string Title, string TypeName, string UnitName, DocumentFlow Flow, DateTimeOffset? CompletedAt);
