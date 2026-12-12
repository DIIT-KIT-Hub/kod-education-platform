namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What became of an archive given to another key (<see cref="AuditArchives.ReEncryptAsync"/>).
/// </summary>
internal enum ArchiveAdoption
{
    /// <summary>
    /// The key does not open it (another trail's archive, or one given to the platform already): left as it is.
    /// </summary>
    NotOpened,

    /// <summary>
    /// Encrypted again with the new key, read back and compared, under the same name.
    /// </summary>
    Adopted,

    /// <summary>
    /// The key opens it but does not read it whole (truncated, damaged): left as it is, for the caller to set aside.
    /// </summary>
    Damaged,
}
