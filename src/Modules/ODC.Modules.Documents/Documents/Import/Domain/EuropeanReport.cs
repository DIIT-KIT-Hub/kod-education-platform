using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Import.Domain;

/// <summary>
/// A report of the check of an imported file by the trusted lists of the EU, kept as the tool wrote it. A later check puts its
/// own in its place.
/// </summary>
public sealed class EuropeanReport : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="EuropeanReport"/> class.
    /// </summary>
    /// <param name="importId">The import.</param>
    /// <param name="kind">Which report it is.</param>
    /// <param name="file">The report.</param>
    /// <param name="madeAt">When the file was checked.</param>
    /// <param name="listsAt">When the trusted lists used were fetched.</param>
    public EuropeanReport(Guid importId, EuropeanReportKind kind, StoredFile file, DateTimeOffset madeAt, DateTimeOffset listsAt)
    {
        ImportId = importId;
        Kind = kind;
        File = file ?? throw new ArgumentNullException(nameof(file));
        MadeAt = madeAt;
        ListsAt = listsAt;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="EuropeanReport"/> class for EF Core.
    /// </summary>
    private EuropeanReport() => File = null!;

    /// <summary>
    /// Gets the import.
    /// </summary>
    public Guid ImportId { get; private set; }

    /// <summary>
    /// Gets which report it is.
    /// </summary>
    public EuropeanReportKind Kind { get; private set; }

    /// <summary>
    /// Gets the report.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets when the file was checked.
    /// </summary>
    public DateTimeOffset MadeAt { get; private set; }

    /// <summary>
    /// Gets when the trusted lists used were fetched.
    /// </summary>
    public DateTimeOffset ListsAt { get; private set; }

    /// <summary>
    /// Takes the report of a later check.
    /// </summary>
    /// <param name="later">That report.</param>
    internal void Replace(EuropeanReport later)
    {
        File = later.File;
        MadeAt = later.MadeAt;
        ListsAt = later.ListsAt;
    }
}
