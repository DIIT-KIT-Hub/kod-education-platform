using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Shared.Files;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// Makes the spools of this process, in the folder of what is on its way (<c>spool</c> of the private folder).
/// </summary>
/// <param name="stores">Knows the private folder.</param>
/// <param name="space">Tells whether the disk has room.</param>
internal sealed class ReportSpools(BlobStores stores, IStorageSpace space)
{
    /// <summary>
    /// Makes an empty spool: a file is on the disk only once something is written.
    /// </summary>
    /// <returns>The spool.</returns>
    public ReportSpool New() => new(stores.SpoolRoot, space);
}
