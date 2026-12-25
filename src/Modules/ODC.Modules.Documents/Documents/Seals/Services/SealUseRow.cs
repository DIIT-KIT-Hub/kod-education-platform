namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// A use of the seal as the database keeps it, whether the seal still counts or was annulled since.
/// </summary>
internal sealed class SealUseRow
{
    /// <summary>
    /// Gets the identifier of the seal.
    /// </summary>
    public required Guid Id { get; init; }

    /// <summary>
    /// Gets the document it was put on.
    /// </summary>
    public required Guid DocumentId { get; init; }

    /// <summary>
    /// Gets the person who put it.
    /// </summary>
    public required Guid UserId { get; init; }

    /// <summary>
    /// Gets the moment.
    /// </summary>
    public required DateTimeOffset SignedAt { get; init; }

    /// <summary>
    /// Gets the code (ЄДРПОУ) of the organization in the certificate.
    /// </summary>
    public required string? OrganizationCode { get; init; }

    /// <summary>
    /// Gets the organization's name in the certificate.
    /// </summary>
    public required string? OrganizationName { get; init; }

    /// <summary>
    /// Gets the serial number of the certificate.
    /// </summary>
    public required string CertificateSerialNumber { get; init; }

    /// <summary>
    /// Gets the certification authority.
    /// </summary>
    public required string CertificateIssuer { get; init; }
}
