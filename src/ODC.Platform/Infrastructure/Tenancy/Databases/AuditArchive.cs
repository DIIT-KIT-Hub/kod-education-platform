namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// An archive of audit entries (<see cref="AuditArchives"/>).
/// </summary>
/// <param name="File">The encrypted file, or <see langword="null"/> when no entry was that old.</param>
/// <param name="Count">The number of entries archived and deleted.</param>
/// <param name="Sha256">The SHA-256 of the content (hex), recorded in the archiving entry.</param>
public sealed record AuditArchive(string? File, long Count, string? Sha256);
