using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.SharedKernel.Dtos;

namespace ODC.Modules.Documents.Acquaintance.Queries.ListAcquaintanceEntries;

/// <summary>
/// A line of a round's sheet.
/// </summary>
/// <param name="Id">The entry.</param>
/// <param name="Person">The person.</param>
/// <param name="Position">Their position when they were added.</param>
/// <param name="Unit">Its unit.</param>
/// <param name="State">Whether they acknowledged the document.</param>
/// <param name="AcknowledgedAt">When.</param>
/// <param name="CertificateSerialNumber">The serial number of the certificate they signed the acknowledgement with, if they
/// signed it.</param>
/// <param name="CertificateIssuer">Who issued it.</param>
public sealed record AcquaintanceEntryDto(
    Guid Id,
    UserRefDto Person,
    string? Position,
    string? Unit,
    AcquaintanceEntryState State,
    DateTimeOffset? AcknowledgedAt,
    string? CertificateSerialNumber,
    string? CertificateIssuer);
