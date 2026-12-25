namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// The marker of a restore whose replacement is under way while the files are in an object storage
/// (<see cref="RestoredObjects"/>).
/// </summary>
/// <param name="Restore">What finishes it (the folder's marker holds the same).</param>
/// <param name="Files">How many restored files were staged.</param>
/// <param name="InPlace">Whether they all took the place of the old ones, so the staged ones may go.</param>
internal sealed record ObjectRestoreMarker(RestoreMarker Restore, int Files, bool InPlace);
