namespace ODC.Web.Hosting;

/// <summary>
/// The arguments of the operator's <c>restore</c>.
/// </summary>
/// <param name="Folder">The folder of the backup.</param>
/// <param name="WithoutTrail">Whether the restore goes on when the audit trail it replaces cannot be kept.</param>
/// <param name="TakeStorage">Whether it goes on although a cabinet said a moment ago that it works with the object storage.</param>
internal sealed record RestoreOrder(string Folder, bool WithoutTrail, bool TakeStorage);
