using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Acquaintance.Domain;

/// <summary>
/// The mark that the people of a round were reminded on a day, by the cabinet or because its keeper asked to. It is saved
/// with the reminder and unique for the round and the day, so nobody is reminded twice a day, whoever is first.
/// </summary>
[AuditIgnore]
public sealed class AcquaintanceNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceNotice"/> class.
    /// </summary>
    /// <param name="roundId">The round.</param>
    /// <param name="day">The Kyiv day.</param>
    /// <param name="kind">Why they were reminded.</param>
    internal AcquaintanceNotice(Guid roundId, DateOnly day, AcquaintanceNoticeKind kind)
    {
        RoundId = roundId;
        Day = day;
        Kind = kind;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="AcquaintanceNotice"/> class for EF Core materialization.
    /// </summary>
    private AcquaintanceNotice()
    {
    }

    /// <summary>
    /// Gets the round.
    /// </summary>
    public Guid RoundId { get; private set; }

    /// <summary>
    /// Gets the Kyiv day.
    /// </summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// Gets why they were reminded.
    /// </summary>
    public AcquaintanceNoticeKind Kind { get; private set; }
}
