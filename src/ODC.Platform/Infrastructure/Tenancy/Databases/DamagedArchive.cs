namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// An earlier archive of the trail of an organization being deleted that its key does not read whole (truncated,
/// damaged): <see cref="AuditArchives.AdoptArchivesOfAsync"/> moves it aside unchanged instead of failing the deletion
/// for ever (reviews R4-V05, R5-V05).
/// </summary>
/// <param name="Name">Its file name.</param>
/// <param name="SetAsideAs">The file name it is kept under (<c>….damaged</c>): no archive any more, never adopted or
/// listed again.</param>
/// <param name="Error">Why it could not be read.</param>
public sealed record DamagedArchive(string Name, string SetAsideAs, string Error);
