using ODC.Modules.Documents.Registration.Dtos;

namespace ODC.Modules.Documents.Registration.Queries.CheckIncomingDuplicate;

/// <summary>
/// Whether a document of a correspondent is registered already.
/// </summary>
/// <param name="Duplicate">The earlier registration, or <see langword="null"/>.</param>
public sealed record IncomingDuplicateDto(DuplicateRegistrationDto? Duplicate);
