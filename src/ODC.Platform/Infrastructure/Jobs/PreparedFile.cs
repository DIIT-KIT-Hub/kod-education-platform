namespace ODC.Platform.Infrastructure.Jobs;

/// <summary>
/// Whose a prepared file is and with which rights it was made, sealed beside the row: a file is given only to that person,
/// and only while their rights are the same.
/// </summary>
/// <param name="JobId">The job.</param>
/// <param name="UserId">The owner.</param>
/// <param name="Kind">The kind.</param>
/// <param name="StorageKey">The key of the file.</param>
/// <param name="Sha256">The SHA-256 of the file.</param>
/// <param name="Name">The name it is given under.</param>
/// <param name="MediaType">Its media type.</param>
/// <param name="Rights">The fingerprint of the rights (<see cref="Tenancy.Authorization.RightsFingerprint"/>).</param>
internal sealed record PreparedFile(Guid JobId, Guid UserId, string Kind, string StorageKey, string Sha256, string Name, string MediaType, string Rights);
