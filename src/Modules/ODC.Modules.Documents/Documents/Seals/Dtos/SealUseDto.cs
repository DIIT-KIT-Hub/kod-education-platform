namespace ODC.Modules.Documents.Documents.Seals.Dtos;

/// <summary>
/// A use of the organization's electronic seal.
/// </summary>
/// <param name="Id">The seal.</param>
/// <param name="UsedAt">When it was put.</param>
/// <param name="UserId">Who put it.</param>
/// <param name="UserName">Their name.</param>
/// <param name="OrganizationName">The organization's name in the certificate.</param>
/// <param name="OrganizationCode">Its code (ЄДРПОУ) there.</param>
/// <param name="CertificateSerialNumber">The serial number of the certificate.</param>
/// <param name="CertificateIssuer">The certification authority.</param>
/// <param name="RegistrationNumber">The number of the document.</param>
/// <param name="DocumentId">The document, when the reader sees it: to open it.</param>
/// <param name="DocumentTitle">Its title, when the reader sees it.</param>
/// <param name="IsAnnulled">Whether the seal counts no more, since the document was changed after it.</param>
public sealed record SealUseDto(
    Guid Id,
    DateTimeOffset UsedAt,
    Guid UserId,
    string UserName,
    string OrganizationName,
    string OrganizationCode,
    string CertificateSerialNumber,
    string CertificateIssuer,
    string RegistrationNumber,
    Guid? DocumentId,
    string? DocumentTitle,
    bool IsAnnulled);
