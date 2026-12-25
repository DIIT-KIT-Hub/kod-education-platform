using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The mark that a contract was reminded of. It is written in the save that queues the reminder and is unique for the
/// contract, the kind, the day the reminder is about and how far ahead it was: of two servers that remind at once only one
/// succeeds. Another end of the contract begins its reminders anew.
/// </summary>
[AuditIgnore]
public sealed class ContractNotice : Entity
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ContractNotice"/> class.
    /// </summary>
    /// <param name="contractId">The card of the contract.</param>
    /// <param name="kind">What about.</param>
    /// <param name="day">The day it is about.</param>
    /// <param name="days">How many days ahead it was set for.</param>
    internal ContractNotice(Guid contractId, ContractNoticeKind kind, DateOnly day, int days)
    {
        ContractId = contractId;
        Kind = kind;
        Day = day;
        Days = days;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ContractNotice"/> class for EF Core materialization.
    /// </summary>
    private ContractNotice()
    {
    }

    /// <summary>
    /// Gets the card of the contract.
    /// </summary>
    public Guid ContractId { get; private set; }

    /// <summary>
    /// Gets what the reminder was about.
    /// </summary>
    public ContractNoticeKind Kind { get; private set; }

    /// <summary>
    /// Gets the end of the contract, or the last day to refuse its prolongation.
    /// </summary>
    public DateOnly Day { get; private set; }

    /// <summary>
    /// Gets how many days ahead the reminder was set for.
    /// </summary>
    public int Days { get; private set; }
}
