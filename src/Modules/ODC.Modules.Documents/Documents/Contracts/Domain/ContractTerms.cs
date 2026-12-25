using System.Globalization;
using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Contracts.Domain;

/// <summary>
/// The card of a contract: the terms of a document whose type is a contract (one card per document). The author fills it in
/// with the draft; once the document is completed every change is kept (<see cref="ContractTermChange"/>). The state is worked
/// out by <see cref="ContractStates"/>; only a closing is stored.
/// </summary>
public sealed class ContractTerms : Entity
{
    /// <summary>
    /// Maximum length of <see cref="Number"/>.
    /// </summary>
    public const int NumberMaxLength = 100;

    /// <summary>
    /// Maximum length of <see cref="Subject"/>.
    /// </summary>
    public const int SubjectMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="Notes"/>.
    /// </summary>
    public const int NotesMaxLength = 2000;

    /// <summary>
    /// Maximum length of <see cref="CloseReason"/>.
    /// </summary>
    public const int ReasonMaxLength = 500;

    /// <summary>
    /// Maximum length of <see cref="DisagreementNote"/>.
    /// </summary>
    public const int DisagreementNoteMaxLength = 500;

    /// <summary>
    /// The length of <see cref="Currency"/>.
    /// </summary>
    public const int CurrencyLength = 3;

    /// <summary>
    /// The largest amount: a browser still counts it to the hundredth.
    /// </summary>
    public const decimal MaxAmount = 9_999_999_999_999.99m;

    /// <summary>
    /// The longest period of a prolongation.
    /// </summary>
    public const int MaxProlongationMonths = 120;

    /// <summary>
    /// The longest notice of a refusal to prolong.
    /// </summary>
    public const int MaxNoticeDays = 365;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContractTerms"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="values">The terms.</param>
    /// <param name="moment">The current moment.</param>
    public ContractTerms(Guid documentId, ContractTermValues values, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(values);
        DocumentId = documentId;
        Subject = string.Empty;
        Apply(values.Checked());
        ChangedAt = moment;
        Raise(new ContractTermsChanged(DocumentId));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="ContractTerms"/> class for EF Core materialization.
    /// </summary>
    private ContractTerms()
    {
        Subject = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Document? Document { get; private set; }

    /// <summary>
    /// Gets the number the parties gave the contract (the document has a registration number of its own).
    /// </summary>
    public string? Number { get; private set; }

    /// <summary>
    /// Gets the day the contract was concluded.
    /// </summary>
    public DateOnly? SignedOn { get; private set; }

    /// <summary>
    /// Gets what the contract is about.
    /// </summary>
    public string Subject { get; private set; }

    /// <summary>
    /// Gets the amount, if the contract has one.
    /// </summary>
    public decimal? Amount { get; private set; }

    /// <summary>
    /// Gets the currency of <see cref="Amount"/> (ISO 4217).
    /// </summary>
    public string? Currency { get; private set; }

    /// <summary>
    /// Gets a value indicating whether <see cref="Amount"/> includes VAT.
    /// </summary>
    public bool IncludesVat { get; private set; }

    /// <summary>
    /// Gets the first day.
    /// </summary>
    public DateOnly? StartsOn { get; private set; }

    /// <summary>
    /// Gets the last day, or <see langword="null"/> for an indefinite contract.
    /// </summary>
    public DateOnly? EndsOn { get; private set; }

    /// <summary>
    /// Gets what becomes of the contract after <see cref="EndsOn"/>.
    /// </summary>
    public ContractProlongation Prolongation { get; private set; }

    /// <summary>
    /// Gets the period of an automatic prolongation.
    /// </summary>
    public int? ProlongationMonths { get; private set; }

    /// <summary>
    /// Gets how many days before the end an automatic prolongation may be refused at the latest.
    /// </summary>
    public int? NoticeDays { get; private set; }

    /// <summary>
    /// Gets the last day to refuse the automatic prolongation (worked out of the end and the notice, kept for the queries).
    /// </summary>
    public DateOnly? NoticeOn { get; private set; }

    /// <summary>
    /// Gets the responsible person.
    /// </summary>
    public Guid? ResponsibleId { get; private set; }

    /// <summary>
    /// Gets the responsible person.
    /// </summary>
    public Member? Responsible { get; private set; }

    /// <summary>
    /// Gets the responsible unit (none: the document's).
    /// </summary>
    public Guid? UnitId { get; private set; }

    /// <summary>
    /// Gets the responsible unit.
    /// </summary>
    public OrganizationUnit? Unit { get; private set; }

    /// <summary>
    /// Gets the notes of whoever keeps the contract.
    /// </summary>
    [AuditMask]
    public string? Notes { get; private set; }

    /// <summary>
    /// Gets the note of whoever keeps the contract on its disagreements (their state is worked out by
    /// <see cref="ContractDisagreements"/>).
    /// </summary>
    [AuditMask]
    public string? DisagreementNote { get; private set; }

    /// <summary>
    /// Gets how the contract was closed, or <see langword="null"/> while it was not.
    /// </summary>
    public ContractClosure? Closure { get; private set; }

    /// <summary>
    /// Gets the day the contract was closed.
    /// </summary>
    public DateOnly? ClosedOn { get; private set; }

    /// <summary>
    /// Gets why it was closed.
    /// </summary>
    [AuditMask]
    public string? CloseReason { get; private set; }

    /// <summary>
    /// Gets who closed it.
    /// </summary>
    public Guid? ClosedById { get; private set; }

    /// <summary>
    /// Gets who closed it.
    /// </summary>
    public Member? ClosedBy { get; private set; }

    /// <summary>
    /// Gets when it was recorded as closed.
    /// </summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    /// <summary>
    /// Gets when the card was changed last: a change names the card its author was shown by it.
    /// </summary>
    public DateTimeOffset ChangedAt { get; private set; }

    /// <summary>
    /// Changes the terms.
    /// </summary>
    /// <param name="values">The new terms.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="userId">Who changes them.</param>
    /// <param name="basisId">The supplementary agreement they come from.</param>
    /// <returns>What changed, a row per term; none when nothing did.</returns>
    public List<ContractTermChange> Change(ContractTermValues values, DateTimeOffset moment, Guid? userId, Guid? basisId)
    {
        ArgumentNullException.ThrowIfNull(values);
        EnsureOpen();
        var before = Current();
        var after = values.Checked();
        var former = Describe(before);
        var changes = Describe(after)
            .Zip(former, static (now, then) => (now.Field, Before: then.Value, After: now.Value))
            .Where(static c => c.Before != c.After)
            .Select(c => new ContractTermChange(DocumentId, c.Field, c.Before, c.After, moment, userId, basisId))
            .ToList();
        if (before.Notes != after.Notes)
        {
            // The record tells that the notes changed, never what they say.
            changes.Add(new ContractTermChange(DocumentId, ContractField.Notes, null, null, moment, userId, basisId));
        }

        if (changes.Count > 0)
        {
            Apply(after);
            ChangedAt = moment;
            Raise(new ContractTermsChanged(DocumentId));
        }

        return changes;
    }

    /// <summary>
    /// Changes the note on the disagreements. The terms stay as they are, so the reminders of them do too: nothing is told of it.
    /// </summary>
    /// <param name="note">The note; none removes it.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="userId">Who writes it.</param>
    /// <returns>The record that it changed, never what it says; <see langword="null"/> when it did not.</returns>
    public ContractTermChange? NoteDisagreements(string? note, DateTimeOffset moment, Guid userId)
    {
        EnsureOpen();
        var text = Guard.OptionalText(note, DisagreementNoteMaxLength, "Нотатка про розбіжності");
        if (text == DisagreementNote)
        {
            return null;
        }

        DisagreementNote = text;
        ChangedAt = moment;
        return new ContractTermChange(DocumentId, ContractField.DisagreementNote, null, null, moment, userId, null);
    }

    /// <summary>
    /// Goes on for as many periods as it takes, once the last day of an automatically prolonged contract has passed.
    /// </summary>
    /// <param name="today">The current Kyiv day.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The change of the end, made by nobody; none when the term is not over.</returns>
    public List<ContractTermChange> RollOver(DateOnly today, DateTimeOffset moment)
        => Closure is null && Prolongation == ContractProlongation.Automatic && ProlongationMonths is { } months && EndsOn is { } end && end < today
            ? Change(Current() with { EndsOn = Prolong(end, months, today) }, moment, null, null)
            : [];

    /// <summary>
    /// Closes the contract for good.
    /// </summary>
    /// <param name="closure">How.</param>
    /// <param name="day">On which day.</param>
    /// <param name="reason">Why (an early end needs it).</param>
    /// <param name="userId">Who records it.</param>
    /// <param name="today">The current Kyiv day.</param>
    /// <param name="moment">The current moment.</param>
    public void Close(ContractClosure closure, DateOnly day, string? reason, Guid userId, DateOnly today, DateTimeOffset moment)
    {
        EnsureOpen();
        if (day > today)
        {
            throw new DomainException(Texts.T("Дата не може бути в майбутньому."));
        }

        if (day < (StartsOn ?? SignedOn))
        {
            throw new DomainException(Texts.T("Договір не може завершитися раніше, ніж починає діяти."));
        }

        CloseReason = closure == ContractClosure.Terminated
            ? Guard.Text(reason, ReasonMaxLength, "Причина розірвання")
            : Guard.OptionalText(reason, ReasonMaxLength, "Примітка");
        Closure = closure;
        ClosedOn = day;
        ClosedById = userId;
        ClosedAt = moment;
        ChangedAt = moment;
        Raise(new ContractTermsChanged(DocumentId));
    }

    /// <summary>
    /// Marks the contract reminded of and tells of it.
    /// </summary>
    /// <param name="kind">What about.</param>
    /// <param name="day">The day it is about.</param>
    /// <param name="days">How many days ahead the reminder was set for.</param>
    /// <returns>The mark.</returns>
    public ContractNotice Remind(ContractNoticeKind kind, DateOnly day, int days)
    {
        Raise(new ContractReminderDue(DocumentId, day, kind switch
        {
            ContractNoticeKind.NoticeDeadline => ContractReminder.NoticeDeadline,
            ContractNoticeKind.Expired => ContractReminder.Expired,
            _ => ContractReminder.Expiring,
        }));
        return new ContractNotice(Id, kind, day, days);
    }

    /// <summary>
    /// The first end that is not in the past, whole periods after the former one. An end on the last day of a month stays the
    /// last day of a month.
    /// </summary>
    /// <param name="end">The former end.</param>
    /// <param name="months">The period.</param>
    /// <param name="today">The current day.</param>
    /// <returns>The new end.</returns>
    internal static DateOnly Prolong(DateOnly end, int months, DateOnly today)
    {
        var isMonthEnd = end.Day == DateTime.DaysInMonth(end.Year, end.Month);
        var next = end;
        for (var period = 1; next < today; period++)
        {
            next = end.AddMonths(period * months);
        }

        return isMonthEnd ? new DateOnly(next.Year, next.Month, DateTime.DaysInMonth(next.Year, next.Month)) : next;
    }

    /// <summary>
    /// The terms as texts that can be compared and kept, the notes aside.
    /// </summary>
    /// <param name="values">The terms.</param>
    /// <returns>The terms, always in the same order.</returns>
    private static (ContractField Field, string? Value)[] Describe(ContractTermValues values)
        =>
        [
            (ContractField.Number, values.Number),
            (ContractField.SignedOn, DayOf(values.SignedOn)),
            (ContractField.Subject, values.Subject),
            (ContractField.Amount, values.Amount?.ToString("0.00", CultureInfo.InvariantCulture)),
            (ContractField.Currency, values.Currency),
            (ContractField.Vat, values.Amount is null ? null : FlagOf(values.IncludesVat)),
            (ContractField.StartsOn, DayOf(values.StartsOn)),
            (ContractField.EndsOn, DayOf(values.EndsOn)),
            (ContractField.Prolongation, values.Prolongation.ToString()),
            (ContractField.ProlongationMonths, values.ProlongationMonths?.ToString(CultureInfo.InvariantCulture)),
            (ContractField.NoticeDays, values.NoticeDays?.ToString(CultureInfo.InvariantCulture)),
            (ContractField.Responsible, values.ResponsibleId?.ToString()),
            (ContractField.Unit, values.UnitId?.ToString()),
        ];

    /// <summary>
    /// A day as it is kept.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    private static string? DayOf(DateOnly? day) => day?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// A flag as it is kept.
    /// </summary>
    /// <param name="value">The flag.</param>
    /// <returns><c>true</c> or <c>false</c>.</returns>
    private static string FlagOf(bool value) => value ? "true" : "false";

    /// <summary>
    /// The terms as they are.
    /// </summary>
    /// <returns>The values.</returns>
    private ContractTermValues Current()
        => new(Number, SignedOn, Subject, Amount, Currency, IncludesVat, StartsOn, EndsOn, Prolongation, ProlongationMonths, NoticeDays, ResponsibleId, UnitId, Notes);

    /// <summary>
    /// Takes checked terms.
    /// </summary>
    /// <param name="values">The terms.</param>
    private void Apply(ContractTermValues values)
    {
        Number = values.Number;
        SignedOn = values.SignedOn;
        Subject = values.Subject;
        Amount = values.Amount;
        Currency = values.Currency;
        IncludesVat = values.IncludesVat;
        StartsOn = values.StartsOn;
        EndsOn = values.EndsOn;
        Prolongation = values.Prolongation;
        ProlongationMonths = values.ProlongationMonths;
        NoticeDays = values.NoticeDays;
        NoticeOn = values is { EndsOn: { } end, NoticeDays: { } days } ? end.AddDays(-days) : null;
        ResponsibleId = values.ResponsibleId;
        UnitId = values.UnitId;
        Notes = values.Notes;
    }

    /// <summary>
    /// Refuses a change of a closed contract.
    /// </summary>
    private void EnsureOpen()
    {
        if (Closure is not null)
        {
            throw new DomainException(Texts.T("Договір уже закрито, тому його умови не змінюються."));
        }
    }
}
