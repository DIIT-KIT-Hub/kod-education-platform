using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Registration.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The registration of a document in a journal: its index becomes the number of the document, once and for good.
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// Gets the flow of the document. It is fixed by the journal it is registered in; an incoming one is incoming from its
    /// creation.
    /// </summary>
    public DocumentFlow Flow { get; private set; }

    /// <summary>
    /// Gets the Kyiv day of the registration in a journal, or <see langword="null"/> for a document no journal holds.
    /// </summary>
    public DateOnly? RegisteredOn { get; private set; }

    /// <summary>
    /// Gets a value indicating whether a journal holds the document: it is never deleted then.
    /// </summary>
    public bool IsRegistered => RegisteredOn is not null;

    /// <summary>
    /// Gets a value indicating whether the route has ended and the document still has no number.
    /// </summary>
    public bool AwaitsRegistration => RegistrationNumber is null && !IsAnnex && Status is DocumentStatus.Signed or DocumentStatus.Approved;

    /// <summary>
    /// Gets a value indicating whether a journal may still take the document (<see cref="EnsureRegistrable"/>).
    /// </summary>
    public bool MayBeRegistered => !IsAnnex && !IsRegistered && Status is not (DocumentStatus.Archived or DocumentStatus.Annulled) && !IsNumberPrinted;

    /// <summary>
    /// Gets a value indicating whether the files stay as they were received: a journal holds the incoming document with its
    /// annexes (asked of the main one).
    /// </summary>
    internal bool KeepsReceivedFiles => IsRegistered && Flow == DocumentFlow.Incoming;

    /// <summary>
    /// Gets a value indicating whether the file the cabinet made prints the number and may not be made anew any more.
    /// </summary>
    private bool IsNumberPrinted => IsComposed && RegistrationNumber is not null && Status is not (DocumentStatus.Draft or DocumentStatus.Rejected);

    /// <summary>
    /// Marks a new document as received from a correspondent.
    /// </summary>
    internal void MarkIncoming()
    {
        EnsureEditable();
        Flow = DocumentFlow.Incoming;
    }

    /// <summary>
    /// Gives a document no journal holds yet the flow of the journal its type is registered in; one that was received stays
    /// incoming.
    /// </summary>
    /// <param name="flow">The flow.</param>
    internal void FollowType(DocumentFlow flow)
    {
        if (!IsRegistered && Flow != DocumentFlow.Incoming)
        {
            Flow = flow;
        }
    }

    /// <summary>
    /// Takes the index of a journal for the number of the document.
    /// </summary>
    /// <param name="stamp">The place in the journal.</param>
    /// <param name="registrarId">Who registered it, or <see langword="null"/> when the end of the route did.</param>
    internal void Register(RegistrationStamp stamp, Guid? registrarId)
    {
        ArgumentNullException.ThrowIfNull(stamp);
        EnsureRegistrable(stamp.Flow);
        RegistrationNumber = Guard.Text(stamp.Index, RegistrationNumberMaxLength, "Реєстраційний номер");
        RegisteredOn = stamp.Day;
        Flow = stamp.Flow;
        if (IsComposed && Status is DocumentStatus.Draft or DocumentStatus.Rejected)
        {
            // The file the cabinet makes prints the number: it is made anew before the document is sent.
            AwaitsFile = true;
        }

        Raise(new DocumentRegistered(Id, registrarId));
    }

    /// <summary>
    /// Refuses a registration the document cannot have.
    /// </summary>
    /// <param name="flow">The flow of the journal.</param>
    /// <exception cref="DomainException">It is an annex, registered, archived, annulled, of another flow, or its number is printed.</exception>
    internal void EnsureRegistrable(DocumentFlow flow)
    {
        if (IsAnnex)
        {
            throw new DomainException(Texts.T("Додаток реєструють разом з основним документом."));
        }

        if (IsRegistered)
        {
            throw new DomainException(Texts.T("Документ уже зареєстровано."));
        }

        if (Status == DocumentStatus.Archived)
        {
            throw new DomainException(Texts.T("Архівний документ не реєструють."));
        }

        if (Status == DocumentStatus.Annulled)
        {
            throw new DomainException(Texts.T("Анульований документ не реєструють."));
        }

        if ((flow == DocumentFlow.Incoming) != (Flow == DocumentFlow.Incoming))
        {
            throw new DomainException(Texts.T("Цей журнал веде документи іншого напряму. Оберіть інший журнал."));
        }

        if (IsNumberPrinted)
        {
            throw new DomainException(Texts.T("Номер цього документа вже надруковано в його файлі, тому змінити його реєстрацією не можна."));
        }
    }

    /// <summary>
    /// Gives a number to a document that has none, or to an annex the one its main document leads to.
    /// </summary>
    /// <param name="number">The number.</param>
    internal void TakeNumber(string number)
    {
        if (RegistrationNumber is not null && !IsAnnex)
        {
            throw new InvalidOperationException("The document has a number already.");
        }

        RegistrationNumber = Guard.Text(number, RegistrationNumberMaxLength, "Реєстраційний номер");
    }

    /// <summary>
    /// Refuses another file for a registered incoming document: the journal holds the one that was received.
    /// </summary>
    private void EnsureFileMayChange()
    {
        if (KeepsReceivedFiles)
        {
            throw new DomainException(Texts.T("Файл зареєстрованого вхідного документа не можна замінити."));
        }
    }
}
