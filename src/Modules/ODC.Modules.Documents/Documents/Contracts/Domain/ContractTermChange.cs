using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// One term of a completed contract that changed: what, from what to what, when, by whom and by which supplementary agreement.
/// The rows are only added; those of one change share its moment.
/// </summary>
public sealed class ContractTermChange : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Before"/> and <see cref="After"/>: the longest term is the subject.
    /// </summary>
    public const int ValueMaxLength = ContractTerms.SubjectMaxLength;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContractTermChange"/> class.
    /// </summary>
    /// <param name="documentId">The contract's document.</param>
    /// <param name="field">The term.</param>
    /// <param name="before">The former value.</param>
    /// <param name="after">The new value.</param>
    /// <param name="changedAt">When.</param>
    /// <param name="userId">Who changed it.</param>
    /// <param name="basisId">The supplementary agreement.</param>
    internal ContractTermChange(Guid documentId, ContractField field, string? before, string? after, DateTimeOffset changedAt, Guid? userId, Guid? basisId)
    {
        DocumentId = documentId;
        Field = field;
        Before = before;
        After = after;
        ChangedAt = changedAt;
        UserId = userId;
        BasisId = basisId;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ContractTermChange"/> class for EF Core materialization.
    /// </summary>
    private ContractTermChange()
    {
    }

    /// <summary>
    /// Gets the contract's document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the term.
    /// </summary>
    public ContractField Field { get; private set; }

    /// <summary>
    /// Gets the former value: a text, a number with a point, a day as <c>yyyy-MM-dd</c>, an identifier.
    /// </summary>
    public string? Before { get; private set; }

    /// <summary>
    /// Gets the new value, written like <see cref="Before"/>.
    /// </summary>
    public string? After { get; private set; }

    /// <summary>
    /// Gets when the term changed.
    /// </summary>
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>
    /// Gets who changed it, or <see langword="null"/> for an automatic prolongation.
    /// </summary>
    public Guid? UserId { get; private set; }

    /// <summary>
    /// Gets who changed it.
    /// </summary>
    public Member? User { get; private set; }

    /// <summary>
    /// Gets the supplementary agreement the change comes from, if one was named.
    /// </summary>
    public Guid? BasisId { get; private set; }
}
