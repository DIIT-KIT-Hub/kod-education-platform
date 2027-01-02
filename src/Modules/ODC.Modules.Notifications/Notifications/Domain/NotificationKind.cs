namespace ODC.Modules.Notifications.Notifications.Domain;

/// <summary>
/// What a notification tells about. The client builds the translated title from it.
/// </summary>
public enum NotificationKind
{
    /// <summary>Someone answered the user's comment on a news article.</summary>
    NewsReply = 0,

    /// <summary>A document waits for the user's signature.</summary>
    DocumentToSign = 1,

    /// <summary>A document of the user got every signature of its route.</summary>
    DocumentSigned = 2,

    /// <summary>A signer or an approver declined a document of the user.</summary>
    DocumentRejected = 3,

    /// <summary>New messages in a chat (one notification per chat until it is read).</summary>
    ChatMessage = 4,

    /// <summary>A new request was submitted (for the people who handle requests).</summary>
    TicketCreated = 5,

    /// <summary>A new answer in a request.</summary>
    TicketReply = 6,

    /// <summary>The state of a request changed.</summary>
    TicketStatusChanged = 7,

    /// <summary>A request was assigned to the user.</summary>
    TicketAssigned = 8,

    /// <summary>A document waits for the user's approval.</summary>
    DocumentToApprove = 9,

    /// <summary>A document waits for the user to confirm that they have read it.</summary>
    DocumentToAcknowledge = 10,

    /// <summary>A document was sent to the user for information.</summary>
    DocumentForInformation = 11,

    /// <summary>A document of the user went through a route without signers: everyone asked approved or acknowledged it.</summary>
    DocumentApproved = 12,

    /// <summary>New comments to a document (one notification per document until it is read).</summary>
    DocumentComment = 13,

    /// <summary>The deadline of a document that waits for the user comes soon or is today.</summary>
    DocumentDeadlineSoon = 14,

    /// <summary>The deadline of a document that waits for the user has passed.</summary>
    DocumentOverdue = 15,

    /// <summary>A participant of a document of the user is past the deadline.</summary>
    DocumentOverdueForAuthor = 16,

    /// <summary>The deadline of a document that waits for the user, or of their own document, was moved.</summary>
    DocumentDeadlineMoved = 17,

    /// <summary>Somebody else did what a document asked of the user: another member of a group, a substitute, or the person
    /// they stand in for.</summary>
    DocumentTaskDone = 18,

    /// <summary>A step of a document is addressed to a position or a group nobody can act for (for the author and those who
    /// manage the document).</summary>
    DocumentStepUnfilled = 19,

    /// <summary>A completed document was brought to the user's notice: a round of acquaintance waits for them.</summary>
    DocumentToAcquaint = 20,

    /// <summary>The user has not acknowledged a document of a round of acquaintance in time.</summary>
    AcquaintanceOverdue = 21,

    /// <summary>A resolution on a document was given to the user.</summary>
    ResolutionAssigned = 22,

    /// <summary>A resolution of the user has a report to accept.</summary>
    ResolutionReported = 23,

    /// <summary>A report of the user was returned.</summary>
    ResolutionReturned = 24,

    /// <summary>A resolution the user worked on is done.</summary>
    ResolutionDone = 25,

    /// <summary>The last day of a resolution that waits for the user comes soon or is today.</summary>
    ResolutionDueSoon = 26,

    /// <summary>The last day of a resolution that waits for the user has passed.</summary>
    ResolutionOverdue = 27,

    /// <summary>A resolution of the user that is under control is overdue.</summary>
    ResolutionOverdueForAuthor = 28,

    /// <summary>The last day of a resolution that waits for the user was moved.</summary>
    ResolutionDueMoved = 29,

    /// <summary>A document waits for the user to put the organization's electronic seal on it.</summary>
    DocumentToSeal = 30,

    /// <summary>A contract the user is responsible for, or the author of, ends soon.</summary>
    ContractExpiring = 31,

    /// <summary>It is the last day to refuse the automatic prolongation of such a contract.</summary>
    ContractNoticeDeadline = 32,

    /// <summary>The term of such a contract is over.</summary>
    ContractExpired = 33,

    /// <summary>Somebody else recorded an absence of the user and named their substitute.</summary>
    AbsenceRecorded = 34,

    /// <summary>The user was named the substitute of a person who will be away.</summary>
    SubstituteAppointed = 35,

    /// <summary>A document of the user, or one they took part in, was annulled by agreement of its parties.</summary>
    DocumentAnnulled = 60,

    /// <summary>A citizen's appeal was given to the user.</summary>
    AppealAssigned = 50,

    /// <summary>The deadline of a citizen's appeal the user works on or watches over comes soon or is today.</summary>
    AppealDueSoon = 51,

    /// <summary>The deadline of a citizen's appeal the user works on or watches over has passed.</summary>
    AppealOverdue = 52,

    /// <summary>It is time to return a citizen's appeal to its applicant, or that time has passed.</summary>
    AppealToReturn = 53,

    /// <summary>The last days to send a citizen's appeal on, or to return it for want of data, end while nobody was given it.</summary>
    AppealFirstReview = 54,

    /// <summary>The last day comes to answer a request for information or to tell in writing that the answer takes longer.</summary>
    AppealExtensionNotice = 55,

    /// <summary>A file the user asked for is ready.</summary>
    ExportReady = 70,

    /// <summary>A file the user asked for could not be made.</summary>
    ExportFailed = 71,

    /// <summary>A file the user gave was checked: its report waits for them.</summary>
    ImportReady = 72,

    /// <summary>The user's confirmed import was saved.</summary>
    ImportFinished = 73,

    /// <summary>The user's import could not be done.</summary>
    ImportFailed = 74,

    /// <summary>The user was let into a deal room.</summary>
    DealJoined = 80,

    /// <summary>Documents were added to a deal room of the user.</summary>
    DealDocumentAdded = 81,

    /// <summary>A file was offered in a deal room the user leads and waits for a decision.</summary>
    DealOfferMade = 82,

    /// <summary>The file the user offered in a deal room was accepted.</summary>
    DealOfferAccepted = 83,

    /// <summary>The file the user offered in a deal room was declined.</summary>
    DealOfferDeclined = 84,
}
