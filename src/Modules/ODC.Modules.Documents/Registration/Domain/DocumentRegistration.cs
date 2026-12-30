using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Text;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Registration.Domain;

/// <summary>
/// The line of a registration journal about a document: one per document, never deleted. Its index and date are fixed; what
/// the registrar wrote besides them may be corrected.
/// </summary>
public sealed class DocumentRegistration
{
    /// <summary>
    /// Maximum length of <see cref="CorrespondentName"/>.
    /// </summary>
    public const int CorrespondentNameMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="CorrespondentNumber"/>.
    /// </summary>
    public const int CorrespondentNumberMaxLength = 100;

    /// <summary>
    /// Maximum length of <see cref="Summary"/>.
    /// </summary>
    public const int SummaryMaxLength = 1000;

    /// <summary>
    /// The highest count of sheets and of annexes.
    /// </summary>
    public const int MaxCount = 100_000;

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRegistration"/> class.
    /// </summary>
    /// <param name="documentId">The document.</param>
    /// <param name="stamp">The place in the journal.</param>
    /// <param name="facts">What the registrar wrote.</param>
    /// <param name="registrarId">Who registered it, or <see langword="null"/> when its route ended and the cabinet did.</param>
    /// <param name="moment">The current moment.</param>
    public DocumentRegistration(Guid documentId, RegistrationStamp stamp, RegistrationFacts facts, Guid? registrarId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        DocumentId = documentId;
        JournalId = stamp.JournalId;
        Flow = stamp.Flow;
        Year = stamp.Year;
        Number = stamp.Number;
        Index = Guard.Text(stamp.Index, Document.RegistrationNumberMaxLength, "Реєстраційний номер");
        RegisteredOn = stamp.Day;
        RegisteredAt = moment;
        RegisteredById = registrarId;
        Describe(facts);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="DocumentRegistration"/> class for EF Core materialization.
    /// </summary>
    private DocumentRegistration()
    {
        Index = string.Empty;
    }

    /// <summary>
    /// Gets the document.
    /// </summary>
    public Guid DocumentId { get; private set; }

    /// <summary>
    /// Gets the journal.
    /// </summary>
    public Guid JournalId { get; private set; }

    /// <summary>
    /// Gets the flow of the journal.
    /// </summary>
    public DocumentFlow Flow { get; private set; }

    /// <summary>
    /// Gets the Kyiv year of the registration.
    /// </summary>
    public int Year { get; private set; }

    /// <summary>
    /// Gets the number in the journal's year.
    /// </summary>
    public long Number { get; private set; }

    /// <summary>
    /// Gets the registration index, which is the number of the document too.
    /// </summary>
    public string Index { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the registration.
    /// </summary>
    public DateOnly RegisteredOn { get; private set; }

    /// <summary>
    /// Gets the moment of the registration.
    /// </summary>
    public DateTimeOffset RegisteredAt { get; private set; }

    /// <summary>
    /// Gets who registered the document, or <see langword="null"/> when the cabinet did as its route ended.
    /// </summary>
    public Guid? RegisteredById { get; private set; }

    /// <summary>
    /// Gets the correspondent in the directory, if it is there.
    /// </summary>
    public Guid? CorrespondentId { get; private set; }

    /// <summary>
    /// Gets the name of the correspondent as it was at the registration.
    /// </summary>
    public string? CorrespondentName { get; private set; }

    /// <summary>
    /// Gets the name without everything but its letters and digits: the same correspondent written differently.
    /// </summary>
    [AuditIgnore]
    public string? CorrespondentKey { get; private set; }

    /// <summary>
    /// Gets the number the correspondent gave the document.
    /// </summary>
    public string? CorrespondentNumber { get; private set; }

    /// <summary>
    /// Gets the date the correspondent gave the document.
    /// </summary>
    public DateOnly? CorrespondentDate { get; private set; }

    /// <summary>
    /// Gets how the document arrived or is sent.
    /// </summary>
    public CorrespondenceWay? Way { get; private set; }

    /// <summary>
    /// Gets what the document is about.
    /// </summary>
    [AuditMask]
    public string? Summary { get; private set; }

    /// <summary>
    /// Gets how many sheets the document has.
    /// </summary>
    public int? SheetCount { get; private set; }

    /// <summary>
    /// Gets how many annexes came or go with it.
    /// </summary>
    public int? AnnexCount { get; private set; }

    /// <summary>
    /// The name of a correspondent without everything but its letters and digits, in upper case.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <returns>The key, or <see langword="null"/> for a name without any.</returns>
    public static string? KeyOf(string? name)
    {
        var key = string.Concat(UnicodeText.ToComposed(name ?? string.Empty).Where(char.IsLetterOrDigit)).ToUpperInvariant();
        return key.Length == 0 ? null : key;
    }

    /// <summary>
    /// The number of a correspondent with its white space made even, so the same number typed twice is one.
    /// </summary>
    /// <param name="number">The number as typed.</param>
    /// <returns>The number, or <see langword="null"/> when there is none.</returns>
    public static string? NumberOf(string? number)
    {
        var text = string.Join(' ', (number ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// Writes what the registrar says of the document.
    /// </summary>
    /// <param name="facts">The facts.</param>
    public void Describe(RegistrationFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var name = Guard.OptionalText(facts.CorrespondentName, CorrespondentNameMaxLength, "Кореспондент");
        var key = KeyOf(name);
        var number = Guard.OptionalText(NumberOf(facts.CorrespondentNumber), CorrespondentNumberMaxLength, "Номер кореспондента");
        if (Flow == DocumentFlow.Incoming && key is null)
        {
            throw new DomainException(Texts.T("Вкажіть, від кого надійшов документ."));
        }

        if (Flow == DocumentFlow.Internal && (name is not null || facts.CorrespondentId is not null || number is not null || facts.CorrespondentDate is not null || facts.Way is not null))
        {
            throw new DomainException(Texts.T("Внутрішній документ не має кореспондента."));
        }

        if (facts.CorrespondentDate > RegisteredOn && Flow == DocumentFlow.Incoming)
        {
            throw new DomainException(Texts.T("Дата документа кореспондента не може бути пізнішою за дату реєстрації."));
        }

        CorrespondentId = facts.CorrespondentId;
        CorrespondentName = name;
        CorrespondentKey = key;
        CorrespondentNumber = number;
        CorrespondentDate = facts.CorrespondentDate;
        Way = facts.Way;
        Summary = Guard.OptionalText(facts.Summary, SummaryMaxLength, "Короткий зміст");
        SheetCount = Count(facts.SheetCount);
        AnnexCount = Count(facts.AnnexCount);
    }

    /// <summary>
    /// Checks a count of sheets or annexes.
    /// </summary>
    /// <param name="count">The count, if it is given.</param>
    /// <returns>The same count.</returns>
    private static int? Count(int? count)
        => count is < 0 or > MaxCount
            ? throw new DomainException(Texts.T("Кількість аркушів і додатків має бути числом від 0 до {0}.", MaxCount))
            : count;
}
