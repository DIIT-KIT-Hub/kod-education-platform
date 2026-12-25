using ODC.Modules.Documents.Registration.Domain;

namespace ODC.Modules.Documents.Registration.Dtos;

/// <summary>
/// A journal a registrar may choose.
/// </summary>
/// <param name="Id">The journal.</param>
/// <param name="Name">The name (of a built-in one translated).</param>
/// <param name="Flow">The flow of the documents it takes.</param>
public sealed record RegistrationJournalOptionDto(Guid Id, string Name, DocumentFlow Flow);
