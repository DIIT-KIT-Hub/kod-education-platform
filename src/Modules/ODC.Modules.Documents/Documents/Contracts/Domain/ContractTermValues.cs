using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The terms of a contract as a person gives them.
/// </summary>
/// <param name="Number">The number the parties gave it.</param>
/// <param name="SignedOn">The day it was concluded.</param>
/// <param name="Subject">What it is about.</param>
/// <param name="Amount">The amount, if it has one.</param>
/// <param name="Currency">The currency of the amount (ISO 4217).</param>
/// <param name="IncludesVat">Whether the amount includes VAT.</param>
/// <param name="StartsOn">The first day.</param>
/// <param name="EndsOn">The last day (none: indefinite).</param>
/// <param name="Prolongation">What becomes of it after the last day.</param>
/// <param name="ProlongationMonths">The period of an automatic prolongation.</param>
/// <param name="NoticeDays">How many days before the end the prolongation may be refused at the latest.</param>
/// <param name="ResponsibleId">The responsible person.</param>
/// <param name="UnitId">The responsible unit.</param>
/// <param name="Notes">The notes.</param>
public sealed record ContractTermValues(
    string? Number,
    DateOnly? SignedOn,
    string Subject,
    decimal? Amount,
    string? Currency,
    bool IncludesVat,
    DateOnly? StartsOn,
    DateOnly? EndsOn,
    ContractProlongation Prolongation,
    int? ProlongationMonths,
    int? NoticeDays,
    Guid? ResponsibleId,
    Guid? UnitId,
    string? Notes)
{
    /// <summary>
    /// The earliest day a contract may name.
    /// </summary>
    private static readonly DateOnly EarliestDay = new(1990, 1, 1);

    /// <summary>
    /// The latest day a contract may name.
    /// </summary>
    private static readonly DateOnly LatestDay = new(2200, 1, 1);

    /// <summary>
    /// Checks the terms and leaves out what says nothing: the currency without an amount, the period without a prolongation.
    /// </summary>
    /// <returns>The terms as they are kept.</returns>
    public ContractTermValues Checked()
    {
        foreach (var day in new[] { SignedOn, StartsOn, EndsOn })
        {
            if (day < EarliestDay || day > LatestDay)
            {
                throw new DomainException(Texts.T("Перевірте дати договору: рік має бути від {0} до {1}.", EarliestDay.Year, LatestDay.Year));
            }
        }

        if (EndsOn < StartsOn)
        {
            throw new DomainException(Texts.T("Договір не може закінчитися раніше, ніж починає діяти."));
        }

        CheckAmount();
        CheckProlongation();
        var isAutomatic = Prolongation == ContractProlongation.Automatic;
        return this with
        {
            Number = Guard.OptionalText(Number, ContractTerms.NumberMaxLength, "Номер договору"),
            Subject = Guard.Text(Subject, ContractTerms.SubjectMaxLength, "Предмет договору"),
            Currency = Amount is null ? null : Currency,
            IncludesVat = Amount is not null && IncludesVat,
            ProlongationMonths = isAutomatic ? ProlongationMonths : null,
            NoticeDays = isAutomatic ? NoticeDays : null,
            Notes = Guard.OptionalText(Notes, ContractTerms.NotesMaxLength, "Нотатки до договору"),
        };
    }

    /// <summary>
    /// Checks the amount and its currency.
    /// </summary>
    private void CheckAmount()
    {
        if (Amount is not { } amount)
        {
            return;
        }

        if (amount is < 0 or > ContractTerms.MaxAmount || decimal.Round(amount, 2) != amount)
        {
            throw new DomainException(Texts.T("Сума договору має бути невід'ємним числом, щонайбільше з двома знаками після коми."));
        }

        if (Currency is not { Length: ContractTerms.CurrencyLength } currency || !currency.All(char.IsAsciiLetterUpper))
        {
            throw new DomainException(Texts.T("Вкажіть валюту трьома великими латинськими літерами, наприклад {0}.", "UAH"));
        }
    }

    /// <summary>
    /// Checks the prolongation.
    /// </summary>
    private void CheckProlongation()
    {
        if (Prolongation != ContractProlongation.Automatic)
        {
            return;
        }

        if (EndsOn is null)
        {
            throw new DomainException(Texts.T("Безстроковий договір не продовжується: вкажіть дату закінчення."));
        }

        if (ProlongationMonths is not (>= 1 and <= ContractTerms.MaxProlongationMonths))
        {
            throw new DomainException(Texts.T("Період продовження має бути від 1 до {0} місяців.", ContractTerms.MaxProlongationMonths));
        }

        if (NoticeDays is not (>= 1 and <= ContractTerms.MaxNoticeDays))
        {
            throw new DomainException(Texts.T("Строк повідомлення про непродовження має бути від 1 до {0} днів.", ContractTerms.MaxNoticeDays));
        }
    }
}
