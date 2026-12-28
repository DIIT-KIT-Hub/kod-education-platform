using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Contracts.Domain;

namespace ODC.Modules.Documents.Documents.Contracts.Commands.SetContractTerms;

/// <summary>
/// Body of <c>PUT /api/v1/documents/{id}/contract</c>.
/// </summary>
/// <param name="Subject">What the contract is about.</param>
/// <param name="Prolongation">What becomes of it after the last day.</param>
/// <param name="IncludesVat">Whether the amount includes VAT.</param>
/// <param name="Number">The number the parties gave it.</param>
/// <param name="SignedOn">The day it was concluded.</param>
/// <param name="Amount">The amount, if it has one.</param>
/// <param name="Currency">The currency of the amount: three capital Latin letters (ISO 4217).</param>
/// <param name="StartsOn">The first day.</param>
/// <param name="EndsOn">The last day (none: indefinite).</param>
/// <param name="ProlongationMonths">The period of an automatic prolongation in months.</param>
/// <param name="NoticeDays">How many days before the end the prolongation may be refused at the latest.</param>
/// <param name="ResponsibleId">The responsible person.</param>
/// <param name="UnitId">The responsible unit (none: that of the document).</param>
/// <param name="Notes">The notes.</param>
/// <param name="ShownChangedAt">
/// When the card the person was shown had been changed last (<c>changedAt</c>), none when it was not filled in yet.
/// </param>
/// <param name="BasisId">The completed supplementary agreement the change comes from.</param>
public sealed record ContractTermsRequestDto(
    [Display(Name = "Предмет договору")][Required][MaxLength(ContractTerms.SubjectMaxLength)] string Subject,
    [Display(Name = "Продовження")][Required] ContractProlongation? Prolongation,
    [Display(Name = "ПДВ")][Required] bool? IncludesVat,
    [Display(Name = "Номер договору")][MaxLength(ContractTerms.NumberMaxLength)] string? Number = null,
    DateOnly? SignedOn = null,
    decimal? Amount = null,
    [Display(Name = "Валюта")][MaxLength(ContractTerms.CurrencyLength)] string? Currency = null,
    DateOnly? StartsOn = null,
    DateOnly? EndsOn = null,
    int? ProlongationMonths = null,
    int? NoticeDays = null,
    Guid? ResponsibleId = null,
    Guid? UnitId = null,
    [Display(Name = "Нотатки до договору")][MaxLength(ContractTerms.NotesMaxLength)] string? Notes = null,
    DateTimeOffset? ShownChangedAt = null,
    Guid? BasisId = null)
{
    /// <summary>
    /// The terms the request holds.
    /// </summary>
    /// <returns>The values, not checked yet.</returns>
    public ContractTermValues ToValues()
        => new(Number, SignedOn, Subject, Amount, Currency, IncludesVat!.Value, StartsOn, EndsOn, Prolongation!.Value, ProlongationMonths, NoticeDays, ResponsibleId, UnitId, Notes);
}
