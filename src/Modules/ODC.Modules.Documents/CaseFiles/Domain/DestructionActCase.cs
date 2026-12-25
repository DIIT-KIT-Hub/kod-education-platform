using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.CaseFiles.Domain;

/// <summary>
/// A case in an act of destruction, as it was when the act was prepared: the act tells what it was about for ever.
/// </summary>
public sealed class DestructionActCase : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="DestructionActCase"/> class.
    /// </summary>
    /// <param name="actId">The act.</param>
    /// <param name="caseFile">The case.</param>
    internal DestructionActCase(Guid actId, CaseFile caseFile)
    {
        ArgumentNullException.ThrowIfNull(caseFile);
        ActId = actId;
        CaseFileId = caseFile.Id;
        OrganizationUnitId = caseFile.OrganizationUnitId;
        Year = caseFile.Year;
        Index = caseFile.Index;
        Title = caseFile.Title;
        RetentionKind = caseFile.RetentionKind;
        RetentionYears = caseFile.RetentionYears;
        ScheduleReference = caseFile.ScheduleReference;
        RetainUntil = caseFile.RetainUntil ?? throw new ArgumentException("A case without the end of its period is not destroyed.", nameof(caseFile));
        DocumentCount = caseFile.DocumentCount;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DestructionActCase"/> class for EF Core materialization.
    /// </summary>
    private DestructionActCase()
    {
        Index = string.Empty;
        Title = string.Empty;
    }

    /// <summary>
    /// Gets the act.
    /// </summary>
    public Guid ActId { get; private set; }

    /// <summary>
    /// Gets the case.
    /// </summary>
    public Guid CaseFileId { get; private set; }

    /// <summary>
    /// Gets the unit that keeps the case.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the year of the case.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the index of the case.
    /// </summary>
    public string Index { get; private set; }

    /// <summary>
    /// Gets the title of the case.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// Gets how the retention period is set.
    /// </summary>
    public CaseRetentionKind RetentionKind { get; private set; }

    /// <summary>
    /// Gets the retention period in years.
    /// </summary>
    public int? RetentionYears { get; private set; }

    /// <summary>
    /// Gets the article of the schedule of documents.
    /// </summary>
    public string? ScheduleReference { get; private set; }

    /// <summary>
    /// Gets the last day the documents had to be kept.
    /// </summary>
    public DateOnly RetainUntil { get; private set; }

    /// <summary>
    /// Gets how many documents the case held.
    /// </summary>
    public int DocumentCount { get; private set; }

    /// <summary>
    /// Gets when the documents of the case were destroyed.
    /// </summary>
    public DateTimeOffset? DestroyedAt { get; private set; }

    /// <summary>
    /// Records that nothing is left of the documents of the case.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void Complete(DateTimeOffset moment) => DestroyedAt = moment;
}
