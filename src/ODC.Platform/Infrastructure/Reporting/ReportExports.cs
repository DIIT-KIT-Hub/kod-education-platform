using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Infrastructure.Reporting;

/// <summary>
/// What every export of a list does alike: the whole list is read at one moment, part by part, then its file is written and
/// the export audited.
/// </summary>
/// <param name="limits">The lane of the unit of work.</param>
/// <param name="writer">Writes the file.</param>
public sealed class ReportExports(ReportLimits limits, IReportWriter writer)
{
    /// <summary>
    /// How many records are read at once.
    /// </summary>
    public const int PartSize = 1_000;

    /// <summary>
    /// Makes the file of a list.
    /// </summary>
    /// <param name="db">The database of the list, which takes the audit entry too.</param>
    /// <param name="format">The format.</param>
    /// <param name="name">The name of the file in Latin letters without a moment and an extension.</param>
    /// <param name="read">Fills the rows given to it and answers with the table of these rows, or with a refusal. It may be
    /// run again after a lost connection, with no rows.</param>
    /// <param name="audit">Adds the audit entry; it is told how many rows the file has.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the refusal.</returns>
    public async Task<Result<DownloadableFile>> MakeAsync(
        DbContext db,
        ReportFormat format,
        string name,
        Func<ReportRows, CancellationToken, Task<Result<ReportTable>>> read,
        Action<int> audit,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(audit);
        using var rows = writer.NewRows();
        var table = await ModelRules.InSnapshotAsync(db, FillAsync, cancellationToken);
        if (!table.IsSuccess)
        {
            return table.Error;
        }

        // The file is written after the read ended, so no transaction waits for it.
        var file = await writer.WriteAsync(table.Value, format, name, cancellationToken);
        if (!file.IsSuccess)
        {
            return file.Error;
        }

        try
        {
            audit(rows.Count);
            await db.SaveChangesAsync(cancellationToken);
            return file;
        }
        catch
        {
            await file.Value.Content.DisposeAsync();
            throw;
        }

        Task<Result<ReportTable>> FillAsync(CancellationToken token)
        {
            rows.Clear();
            return read(rows, token);
        }
    }

    /// <summary>
    /// Reads the records of a list part by part: first which they are and in what order, then <see cref="PartSize"/> of them
    /// at a time, so neither the database nor this process ever holds the whole list.
    /// </summary>
    /// <typeparam name="TKey">The type of the key.</typeparam>
    /// <param name="keys">The keys of the records in the order of the list.</param>
    /// <param name="format">The format of the file.</param>
    /// <param name="read">Reads the records of some keys and adds their rows, in the order of the keys.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal of a list too long for the lane, or <see langword="null"/>.</returns>
    public async Task<Error?> ReadInPartsAsync<TKey>(IQueryable<TKey> keys, ReportFormat format, Func<TKey[], CancellationToken, Task> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(read);

        // One key more than the lane takes tells that there are too many, without reading them all.
        var max = limits.RowsOf(format);
        var found = await (max is { } most ? keys.Take(most + 1) : keys).ToListAsync(cancellationToken);
        if (found.Count > max)
        {
            return ReportLimits.TooLarge();
        }

        foreach (var part in found.Chunk(PartSize))
        {
            await read(part, cancellationToken);
        }

        return null;
    }
}
