using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Counterparties.Domain;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.Modules.Documents.DocumentTypes.Domain;
using ODC.Modules.Notifications.Contracts.Events;
using ODC.Platform.Shared.Domain.Organization;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// An electronic document with its route and collected signatures (aggregate root).
/// </summary>
public sealed partial class Document : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="RegistrationNumber"/>.
    /// </summary>
    public const int RegistrationNumberMaxLength = 32;

    /// <summary>
    /// What the audit trail (whose details are never translated) calls the number of a document that has none yet.
    /// </summary>
    public const string NoNumber = "Без номера";

    /// <summary>
    /// Maximum length of <see cref="Title"/>.
    /// </summary>
    public const int TitleMaxLength = 300;

    /// <summary>
    /// Maximum length of <see cref="Description"/>.
    /// </summary>
    public const int DescriptionMaxLength = 4000;

    /// <summary>
    /// Maximum number of participants on a route, whatever is asked of them.
    /// </summary>
    public const int MaxSigners = 50;

    /// <summary>
    /// The route: signers, approvers, those who acknowledge the document and those who are told of it.
    /// </summary>
    private readonly List<DocumentSigner> _signers = [];

    /// <summary>
    /// The collected signatures.
    /// </summary>
    private readonly List<DocumentSignature> _signatures = [];

    /// <summary>
    /// The signatures that no longer count, kept with their files.
    /// </summary>
    private readonly List<AnnulledSignature> _annulled = [];

    /// <summary>
    /// The refusals that no longer stand on the route.
    /// </summary>
    private readonly List<DocumentRefusal> _refusals = [];

    /// <summary>
    /// The steps of the route addressed to positions and groups.
    /// </summary>
    private readonly List<DocumentRouteAddress> _addresses = [];

    /// <summary>
    /// The tags.
    /// </summary>
    private readonly List<DocumentTag> _tags = [];

    /// <summary>
    /// The counterparties the document names.
    /// </summary>
    private readonly List<DocumentCounterparty> _counterparties = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="Document"/> class.
    /// </summary>
    /// <param name="registrationNumber">The unique registration number, or <see langword="null"/> for a document that gets one as it is registered.</param>
    /// <param name="title">The title.</param>
    /// <param name="description">The optional description.</param>
    /// <param name="documentTypeId">The type of the document.</param>
    /// <param name="authorId">The author's user identifier.</param>
    /// <param name="organizationUnitId">The unit the document belongs to.</param>
    /// <param name="file">The document file.</param>
    public Document(
        string? registrationNumber,
        string title,
        string? description,
        Guid documentTypeId,
        Guid authorId,
        Guid organizationUnitId,
        StoredFile file)
    {
        RegistrationNumber = registrationNumber is null ? null : Guard.Text(registrationNumber, RegistrationNumberMaxLength, "Реєстраційний номер");
        Title = Guard.Text(title, TitleMaxLength, "Назва");
        Description = Guard.OptionalText(description, DescriptionMaxLength, "Опис");
        DocumentTypeId = documentTypeId;
        Fields = [];
        AuthorId = authorId;
        OrganizationUnitId = organizationUnitId;
        File = file ?? throw new ArgumentNullException(nameof(file));
        Revision = 1;
        Status = DocumentStatus.Draft;
        Raise(new DocumentFileStored(Id));
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="Document"/> class for EF Core materialization.
    /// </summary>
    private Document()
    {
        Title = string.Empty;
        Fields = [];
        File = null!;
    }

    /// <summary>
    /// Gets the unique registration number (e.g. <c>2026/000123</c>), or <see langword="null"/> while the document waits for its
    /// registration.
    /// </summary>
    public string? RegistrationNumber { get; private set; }

    /// <summary>
    /// Gets the number as the audit trail names it, also of a document without one.
    /// </summary>
    public string NumberInTrail => RegistrationNumber ?? NoNumber;

    /// <summary>
    /// Gets which revision of what its author writes this is: every saved change of the document's form makes the next one
    /// (<see cref="Revise"/>), and a change made from an earlier one is refused.
    /// </summary>
    public int Revision { get; private set; }

    /// <summary>
    /// Gets the title.
    /// </summary>
    public string Title { get; private set; }

    /// <summary>
    /// Gets the description.
    /// </summary>
    [AuditMask]
    public string? Description { get; private set; }

    /// <summary>
    /// Gets the identifier of the type.
    /// </summary>
    public Guid DocumentTypeId { get; private set; }

    /// <summary>
    /// Gets the type.
    /// </summary>
    public DocumentType? DocumentType { get; private set; }

    /// <summary>
    /// Gets the values of the type's own fields, as they were when the document was last saved.
    /// </summary>
    public IReadOnlyList<DocumentFieldValue> Fields { get; private set; }

    /// <summary>
    /// Gets the tags.
    /// </summary>
    public IReadOnlyCollection<DocumentTag> Tags => _tags;

    /// <summary>
    /// Gets the counterparties the document names.
    /// </summary>
    public IReadOnlyCollection<DocumentCounterparty> Counterparties => _counterparties;

    /// <summary>
    /// Gets the life-cycle state.
    /// </summary>
    public DocumentStatus Status { get; private set; }

    /// <summary>
    /// Gets the signature format the author chose for the route: every signer signs in it, and in a cumulative format
    /// the newest signature file holds the document with every signature.
    /// </summary>
    public SignatureFormat SignatureFormat { get; private set; }

    /// <summary>
    /// Gets the packaging of the route's signatures (see <see cref="SignatureChain.PackagingOf"/>).
    /// </summary>
    public SignaturePackaging SignaturePackaging { get; private set; }

    /// <summary>
    /// Gets the signature level of the route (one of <see cref="SignatureChain.LevelsOf"/> its format; for an ASiC
    /// container it also says which signature the container holds: <see cref="SignatureChain.InsideOf"/>).
    /// </summary>
    public string SignatureLevel { get; private set; } = SignatureChain.DefaultLevelOf(SignatureFormat.CAdES);

    /// <summary>
    /// Gets a value indicating whether the document goes to recipients in the EU: every signature of the route is then made with an
    /// ECDSA or RSA key and SHA-2, in a format and at a level of <see cref="SignatureChain.IsInternational"/>.
    /// </summary>
    public bool SignatureInternational { get; private set; }

    /// <summary>
    /// Gets the author's user identifier.
    /// </summary>
    public Guid AuthorId { get; private set; }

    /// <summary>
    /// Gets the author.
    /// </summary>
    public Member? Author { get; private set; }

    /// <summary>
    /// Gets the identifier of the unit the document belongs to.
    /// </summary>
    public Guid OrganizationUnitId { get; private set; }

    /// <summary>
    /// Gets the unit the document belongs to.
    /// </summary>
    public OrganizationUnit? OrganizationUnit { get; private set; }

    /// <summary>
    /// Gets the document file.
    /// </summary>
    public StoredFile File { get; private set; }

    /// <summary>
    /// Gets the state an archived document had, which it gets back when it is restored (<see cref="Restore"/>);
    /// <see langword="null"/> while it is not in the archive.
    /// </summary>
    public DocumentStatus? ArchivedFrom { get; private set; }

    /// <summary>
    /// Gets the moment the document was sent along its route.
    /// </summary>
    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>
    /// Gets the moment the route was completed (signed, approved or rejected).
    /// </summary>
    public DateTimeOffset? CompletedAt { get; private set; }

    /// <summary>
    /// Gets the participants of the route; <see cref="DocumentSigner.Order"/> says their places.
    /// </summary>
    public IReadOnlyCollection<DocumentSigner> Signers => _signers;

    /// <summary>
    /// Gets the steps of the route addressed to positions and groups. They are read with every document: a step nobody was
    /// found for yet holds the route like a participant does.
    /// </summary>
    public IReadOnlyCollection<DocumentRouteAddress> Addresses => _addresses;

    /// <summary>
    /// Gets the document as it was last sent to its signers, while the author corrects it: set by the first change of a
    /// document that came back from them, gone when it is sent again. <see langword="null"/> means that the signers were
    /// sent the document as it is (or were sent nothing yet).
    /// </summary>
    public SentVersion? SentVersion { get; private set; }

    /// <summary>
    /// Gets the collected signatures.
    /// </summary>
    public IReadOnlyCollection<DocumentSignature> Signatures => _signatures;

    /// <summary>
    /// Gets the signatures that no longer count because the document changed after they were made.
    /// </summary>
    public IReadOnlyCollection<AnnulledSignature> AnnulledSignatures => _annulled;

    /// <summary>
    /// Gets the refusals that no longer stand on the route (the participant taken off it, the document sent again).
    /// </summary>
    public IReadOnlyCollection<DocumentRefusal> Refusals => _refusals;

    /// <summary>
    /// Gets a value indicating whether the document may be deleted: nobody has signed any version of it, its route
    /// did not end with an approval, no journal holds it and it annuls nothing. A draft whose signatures were annulled keeps them as evidence, so it is archived
    /// instead (review M7).
    /// </summary>
    public bool CanBeDeleted => !IsImported && _signatures.Count == 0 && _annulled.Count == 0 && !IsRegistered && !IsAnnulmentAct
        && Status is not (DocumentStatus.Approved or DocumentStatus.Archived or DocumentStatus.Annulled);

    /// <summary>
    /// Gets a value indicating whether the document may be archived: signed, approved, rejected, annulled, or a draft that keeps
    /// annulled signatures or stands in a journal (it can no longer be deleted). One whose parties are deciding on its annulment
    /// waits for them, and an act of annulment goes to the archive only with the document it is about, while that one exists.
    /// </summary>
    public bool CanBeArchived => !IsBeingAnnulled && AnnulsDocumentId is null
        && (Status is DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Rejected or DocumentStatus.Annulled
            || (Status == DocumentStatus.Draft && (_annulled.Count > 0 || IsRegistered)));

    /// <summary>
    /// Gets the signer who holds the turn to add the next signature (see <see cref="BeginSigning"/>), if any.
    /// </summary>
    public Guid? SigningTurnUserId { get; private set; }

    /// <summary>
    /// Gets the moment the current signing turn was first taken: renewing it never makes it longer than
    /// <see cref="SignatureChain.LongestTurn"/> from then.
    /// </summary>
    public DateTimeOffset? SigningTurnStartedAt { get; private set; }

    /// <summary>
    /// Gets the moment the current signing turn ends.
    /// </summary>
    public DateTimeOffset? SigningTurnExpiresAt { get; private set; }

    /// <summary>
    /// Gets the first signature.
    /// </summary>
    public DocumentSignature? FirstSignature => _signatures.OrderBy(static s => s.CreatedAt).ThenBy(static s => s.Id).FirstOrDefault();

    /// <summary>
    /// Gets the newest signature. In a cumulative format (<see cref="SignatureChain"/>) its file holds every signature of
    /// the document, and the next signer adds theirs to it.
    /// </summary>
    public DocumentSignature? LatestSignature => _signatures.OrderBy(static s => s.CreatedAt).ThenBy(static s => s.Id).LastOrDefault();

    /// <summary>
    /// Gets a value indicating whether the author may change the document: a draft, or a rejected document that is being
    /// corrected before it is sent again. A refused act of annulment is not corrected: another one is made.
    /// </summary>
    public bool IsEditable => Status == DocumentStatus.Draft || (Status == DocumentStatus.Rejected && !IsAnnulmentAct);

    /// <summary>
    /// Gets a value indicating whether the document is with its participants now: on its route or at the end of it.
    /// Everyone on its route sees it then, whatever their stage; a route being written or corrected opens the document to nobody new.
    /// </summary>
    public bool IsSent => Status is DocumentStatus.InSigning or DocumentStatus.Signed or DocumentStatus.Approved or DocumentStatus.Annulled;

    /// <summary>
    /// Gets the stage of the route the document is on: the first one that still waits for somebody.
    /// <see langword="null"/> while the document is not on its route, and while it waits for the others of its package.
    /// </summary>
    public int? CurrentStage => Status == DocumentStatus.InSigning && !WaitsForPackage ? FirstWaitingStage() : null;

    /// <summary>
    /// Gets a value indicating whether the route asks somebody to act, a person, a position or a group.
    /// </summary>
    public bool AsksSomebody => _invited.Count > 0 || _signers.Exists(static s => RouteRules.IsBlocking(s.Role)) || _addresses.Exists(static a => RouteRules.IsBlocking(a.Role));

    /// <summary>
    /// Gets the deadline of those the document waits for now, or <see langword="null"/> without one.
    /// </summary>
    public DateTimeOffset? CurrentDueAt => CurrentStage is { } stage
        ? _signers.Where(s => s.Stage == stage && s.Status == SignerStatus.Pending).Select(static s => s.DueAt).Concat(InvitedWaitingOn(stage).Select(static i => i.DueAt)).Max()
        : null;

    /// <summary>
    /// What a signer hears whose signature is of a file the document no longer has.
    /// </summary>
    /// <returns>The message.</returns>
    public static string FileChangedMessage() => Texts.T("Поки Ви підписували, автор змінив документ. Відкрийте його й підпишіть ще раз.");

    /// <summary>
    /// Updates the descriptive data of a draft or a rejected document. These details are not part of the signed file,
    /// so existing signatures stay valid.
    /// </summary>
    /// <param name="title">The new title.</param>
    /// <param name="description">The new description.</param>
    /// <param name="documentTypeId">The new type; the document keeps its number.</param>
    /// <param name="organizationUnitId">The unit the document belongs to.</param>
    public void UpdateDetails(string title, string? description, Guid documentTypeId, Guid organizationUnitId)
    {
        EnsureEditable();
        KeepSentVersion();
        Title = Guard.Text(title, TitleMaxLength, "Назва");
        Description = Guard.OptionalText(description, DescriptionMaxLength, "Опис");
        DocumentTypeId = documentTypeId;
        OrganizationUnitId = organizationUnitId;
    }

    /// <summary>
    /// Sets the values of the type's own fields and the tags of a draft or a rejected document. Like the title, they are not
    /// part of the signed file, so existing signatures stay valid.
    /// </summary>
    /// <param name="fields">The values, checked against the type (<see cref="DocumentFields.Read(IReadOnlyList{DocumentFieldDefinition}, IReadOnlyList{DocumentFieldInput})"/>).</param>
    /// <param name="tags">The tags (<see cref="DocumentTag.Read"/>).</param>
    public void FillIn(IReadOnlyList<DocumentFieldValue> fields, IReadOnlyList<string> tags)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var chosen = DocumentTag.Read(tags);
        EnsureEditable();
        KeepSentVersion();
        if (!fields.SequenceEqual(Fields))
        {
            Fields = fields;
        }

        // A tag that stays keeps its row, so only what changed is written.
        _tags.RemoveAll(t => !chosen.Contains(t.Tag, StringComparer.OrdinalIgnoreCase));
        var added = chosen.Where(tag => !_tags.Exists(t => string.Equals(t.Tag, tag, StringComparison.OrdinalIgnoreCase))).ToList();
        _tags.AddRange(added.ConvertAll(tag => new DocumentTag(Id, tag)));
    }

    /// <summary>
    /// Sets the counterparties a draft or a rejected document names, under the rules of its tags.
    /// </summary>
    /// <param name="counterparties">The counterparties (<see cref="DocumentCounterparty.Read"/>).</param>
    public void SetCounterparties(IReadOnlyList<Guid> counterparties)
    {
        var chosen = DocumentCounterparty.Read(counterparties);
        EnsureEditable();
        KeepSentVersion();

        // One that stays keeps its row, so only what changed is written.
        _counterparties.RemoveAll(c => !chosen.Contains(c.CounterpartyId));
        var added = chosen.Where(id => !_counterparties.Exists(c => c.CounterpartyId == id)).ToList();
        _counterparties.AddRange(added.ConvertAll(id => new DocumentCounterparty(Id, id)));
    }

    /// <summary>
    /// Replaces the file of a draft or a rejected document. Every signature was made on the previous file, so all of them
    /// are removed from the document; the caller keeps them with <see cref="Annul"/>. Refused while another person holds
    /// the signing turn: they are signing the file they were shown.
    /// </summary>
    /// <param name="file">The new file.</param>
    /// <param name="userId">Who replaces it.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The removed signatures.</returns>
    public IReadOnlyList<DocumentSignature> ReplaceFile(StoredFile file, Guid userId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(file);
        EnsureEditable();
        EnsureFileMayChange();
        EnsureNobodyElseSigns(userId, moment);

        KeepSentVersion();
        File = file;
        ClearSigningTurn();
        var removed = _signatures.ToList();
        _signatures.Clear();
        Raise(new DocumentFileStored(Id));
        return removed;
    }

    /// <summary>
    /// Replaces the route of a draft or a rejected document. Signatures of users who are no longer its signers are
    /// removed (the caller keeps them with <see cref="Annul"/>); signatures of the remaining signers are kept.
    /// </summary>
    /// <param name="stages">The stages in order, each with its participants.</param>
    /// <param name="moment">When the author saves the route: a person the route did not name yet is admitted from then
    /// on (<see cref="DocumentSigner.AdmittedAt"/>); one it named keeps their admission, so saving a draft for any
    /// other reason lets nobody who left the organization back in (review R2-Q02).</param>
    /// <returns>The removed signatures.</returns>
    public IReadOnlyList<DocumentSignature> SetRoute(IReadOnlyList<RouteStage> stages, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(stages);
        EnsureEditable();
        var steps = RouteRules.Lay(stages);
        var conditional = StageConditions.Of(stages);
        EnsureNoneInvitedToPackage(steps);
        var removed = ChangeRoute(steps, _ => moment, moment);
        SetConditionalStages(conditional);
        return removed;
    }

    /// <summary>
    /// Takes the author's choice of the route's signature for a corrected document: what the choice leaves out stays
    /// as it is, except PAdES, which a file that is no longer a PDF cannot keep (it gets the default format), and a kept
    /// level the new format does not have (it gets that format's default). A route for recipients in the EU keeps only what
    /// suits it (<see cref="SignatureChain.IsInternational"/>).
    /// </summary>
    /// <param name="format">The signature format, or <see langword="null"/> to keep it.</param>
    /// <param name="packaging">The packaging, or <see langword="null"/> to keep it.</param>
    /// <param name="level">The signature level, or <see langword="null"/> to keep it.</param>
    /// <param name="international">Whether the document goes to recipients in the EU, or <see langword="null"/> to keep that.</param>
    /// <returns>The removed signatures (see <see cref="SetSignatureProfile"/>).</returns>
    public IReadOnlyList<DocumentSignature> ChooseSignature(SignatureFormat? format, SignaturePackaging? packaging, string? level, bool? international = null)
    {
        var abroad = international ?? SignatureInternational;
        var suits = (SignatureFormat != SignatureFormat.PAdES || File.IsPdf) && (!abroad || SignatureFormat is SignatureFormat.PAdES or SignatureFormat.AsicE);
        var chosen = format ?? (suits ? SignatureFormat : SignatureChain.DefaultFormat(File.IsPdf, abroad));
        var keepsLevel = SignatureChain.IsLevelOf(chosen, SignatureLevel) && (!abroad || SignatureChain.IsInternational(chosen, SignatureLevel));
        return SetSignatureProfile(chosen, packaging ?? SignaturePackaging, level ?? (keepsLevel ? SignatureLevel : SignatureChain.DefaultLevelOf(chosen)), abroad);
    }

    /// <summary>
    /// Sets the signature format, packaging and level every signer of the route signs with. Only a cumulative format
    /// may be chosen, so the route ends with one file that holds the document with every signature (XAdES and ASiC-S
    /// stay only where an earlier version chose them). Signatures of another format or packaging, or of another kind inside an ASiC
    /// container, cannot be continued: the whole chain is removed (the caller keeps it with <see cref="Annul"/>);
    /// another level of the same kind keeps them (<see cref="SignatureChain.Continues"/>). A document that begins to go to
    /// recipients in the EU loses them all too: nobody asked their keys for an algorithm that can be read there.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The packaging (CAdES only; the other formats envelop the data).</param>
    /// <param name="level">The signature level (one of <see cref="SignatureChain.LevelsOf"/> the format).</param>
    /// <param name="international">Whether the document goes to recipients in the EU.</param>
    /// <returns>The removed signatures.</returns>
    public IReadOnlyList<DocumentSignature> SetSignatureProfile(SignatureFormat format, SignaturePackaging packaging, string level, bool international = false)
    {
        EnsureEditable();
        if (!Enum.IsDefined(format) || (format != SignatureFormat && !SignatureChain.IsCumulative(format)))
        {
            throw new DomainException(Texts.T("Оберіть формат, у якому підписи всіх підписантів збираються в одному файлі: CAdES, PAdES або ASiC-E."));
        }

        if (format == SignatureFormat.PAdES && !File.IsPdf)
        {
            throw new DomainException(Texts.T("Формат PAdES доступний лише для PDF-документів."));
        }

        if (!SignatureChain.IsLevelOf(format, level))
        {
            throw new DomainException(Texts.T("Оберіть рівень підпису, який відповідає обраному формату."));
        }

        if (!Enum.IsDefined(packaging))
        {
            throw new DomainException(Texts.T("Оберіть розміщення підпису: окремо від даних або разом з даними."));
        }

        if (international && !SignatureChain.IsInternational(format, level))
        {
            throw new DomainException(SignatureChain.NotInternationalMessage());
        }

        KeepSentVersion();
        var beginsAbroad = international && !SignatureInternational;
        SignatureInternational = international;
        packaging = SignatureChain.PackagingOf(format, packaging);
        SignatureFormat = format;
        SignaturePackaging = packaging;
        SignatureLevel = level;

        if (!beginsAbroad && _signatures.TrueForAll(s => SignatureChain.Continues(s.Format, s.Packaging, s.Level, format, packaging, level)))
        {
            return [];
        }

        var removed = _signatures.ToList();
        _signatures.Clear();
        return removed;
    }

    /// <summary>
    /// Sends the draft (or a corrected rejected document) along its route. Signers who already signed the current file keep
    /// their signatures and are not asked again; everyone else acts (again), so an approval or an acknowledgement of an
    /// earlier sending counts for nothing. When nobody is left, the route is complete.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    public void Submit(DateTimeOffset moment)
    {
        if (!IsEditable)
        {
            throw new DomainException(Texts.T("Надіслати на підпис можна лише чернетку або відхилений документ."));
        }

        if (!AsksSomebody)
        {
            throw new DomainException(RouteRules.NobodyActsMessage());
        }

        if (AwaitsFile)
        {
            throw new DomainException(AwaitsFileMessage());
        }

        // A person with a certificate issued in the EU signs in a program of their own, which adds its signature only to a
        // PDF or an ASiC-E container: the formats of a route made for the EU.
        if (!SignatureInternational && _invited.Exists(static i => i.IsEuropean))
        {
            throw new DomainException(EuropeanIdentifier.ProfileRequiredMessage());
        }

        EnsureConditionsDecided();
        KeepRefusals();
        ForgetAddressees();
        foreach (var signer in _signers)
        {
            var signature = _signatures.Where(s => Fulfils(s, signer)).MaxBy(static s => s.SignedAt);
            if (signature is null)
            {
                signer.Reset();
            }
            else
            {
                signer.MarkSigned(signature.SignedAt);
                signer.TakeActor(signature.UserId ?? signer.UserId);
            }
        }

        AskInvited();
        SentVersion = null;
        Status = DocumentStatus.InSigning;
        SubmittedAt = moment;
        CompletedAt = null;
        UpdatedAt = moment;
        Advance(moment);
        Tell(AuthorId, DocumentProgressStep.Sent);
    }

    /// <summary>
    /// Returns a document from its route back to the draft state (only before anyone signed it, and not while a signer
    /// holds the signing turn); an act of annulment ends instead, signed by some already or not. The approvals and acknowledgements made so far go: the next sending asks for them again.
    /// </summary>
    /// <param name="userId">Who withdraws it.</param>
    /// <param name="moment">The current moment.</param>
    public void Withdraw(Guid userId, DateTimeOffset moment)
    {
        EnsureStatus(DocumentStatus.InSigning, Texts.T("Відкликати можна лише документ на підписанні."));
        if (_signatures.Count > 0 && !IsAnnulmentAct)
        {
            throw new DomainException(Texts.T("Документ уже має підписи, його не можна відкликати."));
        }

        EnsureNobodyElseSigns(userId, moment);
        ClearSigningTurn();
        if (IsAnnulmentAct)
        {
            WithdrawAct(moment);
            return;
        }

        var previous = _signers.ConvertAll(static s => s.UserId);
        ForgetAddressees();
        Withhold(previous);
        _signers.ForEach(static s => s.Reset());
        _invited.ForEach(static i => i.Reset());
        Status = DocumentStatus.Draft;
        WaitsForPackage = false;
        SubmittedAt = null;
        Tell(AuthorId, DocumentProgressStep.Withdrawn);
    }

    /// <summary>
    /// Determines whether the given user is the signer whose turn it is now, or the keeper of the seal whose turn it is to
    /// put it.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <returns><see langword="true"/> when the user may sign (seal) or reject the document now.</returns>
    public bool IsAwaitingSignatureFrom(Guid userId) => IsAwaiting(userId, ParticipantRole.Sign) || IsAwaiting(userId, ParticipantRole.Seal);

    /// <summary>
    /// Determines whether the document waits now for this person to act in this role: they are on the current stage and
    /// have not acted yet.
    /// </summary>
    /// <param name="userId">The user identifier.</param>
    /// <param name="role">What would be asked of them.</param>
    /// <returns><see langword="true"/> when it does; never for those who are only told of the document.</returns>
    public bool IsAwaiting(Guid userId, ParticipantRole role)
        => RouteRules.IsBlocking(role)
            && CurrentStage is { } stage
            && (_signers.Exists(s => s.UserId == userId && s.Role == role && s.Stage == stage && s.Status == SignerStatus.Pending)
                || (role == ParticipantRole.Sign && InvitedWaitingOn(stage).Exists(i => i.Id == userId)));

    /// <summary>
    /// Determines whether another signer holds the signing turn right now.
    /// </summary>
    /// <param name="userId">The user who wants to sign.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns><see langword="true"/> when someone else is signing.</returns>
    public bool IsSigningTurnHeldByOther(Guid userId, DateTimeOffset moment)
        => SigningTurnUserId is { } holder && holder != userId && SigningTurnExpiresAt > moment;

    /// <summary>
    /// Takes (or renews) the turn to add the next signature. Signatures are added one after another, each to the file the
    /// previous signer produced; in a parallel route the turn keeps two signers from building on the same version. While it
    /// lasts the author neither withdraws the document nor replaces its file, so renewing it has a limit
    /// (<see cref="SignatureChain.LongestTurn"/>): a turn ends whatever its holder does. The limit is of one turn, not of a
    /// person (review R3-C06): once it ended, the same signer may take a new one at once while the document still waits for
    /// their signature, so it does not stop somebody who keeps taking turns on purpose.
    /// </summary>
    /// <param name="userId">The signer.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant the signer stands in for, or <see langword="null"/>.</param>
    /// <returns>The moment the turn ends.</returns>
    public DateTimeOffset BeginSigning(Guid userId, DateTimeOffset moment, Guid? actedFor = null)
    {
        if (!IsAwaitingSignatureFrom(actedFor ?? userId))
        {
            throw new DomainException(Texts.T("Документ зараз не очікує Вашого підпису."));
        }

        if (IsSigningTurnHeldByOther(userId, moment))
        {
            throw new DomainException(Texts.T("Зараз документ підписує інший підписант. Зачекайте, поки він завершить."));
        }

        var renewed = SigningTurnUserId == userId && SigningTurnExpiresAt > moment;
        var started = renewed ? SigningTurnStartedAt ?? moment : moment;
        var expires = moment + SignatureChain.TurnDuration;
        var latest = started + SignatureChain.LongestTurn;
        SigningTurnUserId = userId;
        SigningTurnStartedAt = started;
        SigningTurnExpiresAt = expires < latest ? expires : latest;
        UpdatedAt = moment;
        return SigningTurnExpiresAt.Value;
    }

    /// <summary>
    /// Gives up the signing turn (the signer closed the signing window).
    /// </summary>
    /// <param name="userId">The signer.</param>
    public void EndSigning(Guid userId)
    {
        if (SigningTurnUserId == userId)
        {
            ClearSigningTurn();
        }
    }

    /// <summary>
    /// Tells whether a signature of this format, packaging and level is the one the author chose for the route (what the
    /// browser says it made; the level itself is then read from the signature).
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The signature packaging.</param>
    /// <param name="level">The signature level.</param>
    /// <returns><see langword="true"/> when every signer signs so.</returns>
    public bool IsSignedWith(SignatureFormat format, SignaturePackaging packaging, string? level)
        => format == SignatureFormat && packaging == SignaturePackaging && level == SignatureLevel;

    /// <summary>
    /// Tells whether the document still has the file with this digest.
    /// </summary>
    /// <param name="sha256">The SHA-256 (hexadecimal).</param>
    /// <returns><see langword="true"/> when it is the document's file now.</returns>
    public bool IsFile(string sha256) => string.Equals(File.Sha256, sha256, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Attaches a signature created by the current signer and advances the route.
    /// </summary>
    /// <param name="userId">The signer's user identifier, or the step's of a person without an account
    /// (<see cref="InvitedSigner"/>).</param>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The signature packaging.</param>
    /// <param name="level">The level the server found in the signature: the route's or a higher one.</param>
    /// <param name="keyMedia">The type of the key storage.</param>
    /// <param name="file">The stored signature file.</param>
    /// <param name="certificate">The signer's certificate data.</param>
    /// <param name="signedAt">The signing time.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="baseSignatureId">The signature whose file the new one was added to: the newest signature in a
    /// cumulative format, <see langword="null"/> for the first signature and for XAdES.</param>
    /// <param name="check">Who verified the signature when it was received.</param>
    /// <param name="signedFileSha256">The SHA-256 of the document file the signature was verified against: a signature of
    /// a file the document no longer has is never attached.</param>
    /// <param name="actedFor">The absent participant in whose place the signer signs, with a key of their own, or
    /// <see langword="null"/>. Whether they may is the caller's rule (<c>RouteActing</c>).</param>
    /// <param name="seal">The organization whose seal it is, or <see langword="null"/> for the person's own signature: a
    /// step that asks for one is never fulfilled by the other.</param>
    /// <returns>The created signature.</returns>
    public DocumentSignature AddSignature(
        Guid userId,
        SignatureFormat format,
        SignaturePackaging packaging,
        string? level,
        KeyMediaType keyMedia,
        StoredFile file,
        SignerCertificate certificate,
        DateTimeOffset signedAt,
        DateTimeOffset moment,
        Guid? baseSignatureId,
        SignatureCheck check,
        string signedFileSha256,
        Guid? actedFor = null,
        SealOwner? seal = null)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(certificate);

        var step = actedFor ?? userId;
        if (!IsAwaiting(step, seal is null ? ParticipantRole.Sign : ParticipantRole.Seal))
        {
            throw new DomainException(seal is null ? Texts.T("Документ зараз не очікує Вашого підпису.") : Texts.T("Документ зараз не очікує від Вас печатки організації."));
        }

        if (format == SignatureFormat.PAdES && !File.IsPdf)
        {
            throw new DomainException(Texts.T("Формат PAdES доступний лише для PDF-документів."));
        }

        if (IsSigningTurnHeldByOther(userId, moment))
        {
            throw new DomainException(Texts.T("Зараз документ підписує інший підписант. Зачекайте, поки він завершить."));
        }

        // The level is the one the server found in the signature: the same as the route's or a higher one of its kind.
        if (format != SignatureFormat || packaging != SignaturePackaging || !SignatureChain.IsAtLeast(level, SignatureLevel))
        {
            throw new DomainException(Texts.T("Підпишіть документ у форматі, з розміщенням і рівнем підпису, які задав автор маршруту."));
        }

        // The file may have changed while the signature was being verified: it would then stand under bytes nobody signed.
        if (!IsFile(signedFileSha256))
        {
            throw new DomainException(FileChangedMessage());
        }

        // Each signer adds a signature to the newest version; a signature made on an older one would drop a signature.
        var expectedBase = SignatureChain.IsCumulative(format) ? LatestSignature?.Id : null;
        if (baseSignatureId != expectedBase)
        {
            throw new DomainException(Texts.T("Поки Ви підписували, документ підписав інший підписант. Підпишіть останню версію ще раз."));
        }

        var invited = FindInvited(step);
        var signature = new DocumentSignature(Id, userId, format, packaging, level, keyMedia, file, certificate, signedAt, moment, check, baseSignatureId, File.Sha256, step == userId ? null : step, invited, seal);
        _signatures.Add(signature);
        EndSigning(userId);

        // Touching the root makes concurrent signers collide on the optimistic concurrency token.
        UpdatedAt = moment;
        if (invited is null)
        {
            StepOf(step).MarkSigned(moment);
            Settle(step, userId, moment);
        }
        else
        {
            invited.MarkSigned(moment);
        }

        Advance(moment);
        Tell(userId, seal is null ? DocumentProgressStep.Signed : DocumentProgressStep.Sealed);
        return signature;
    }

    /// <summary>
    /// Declines to sign the document.
    /// </summary>
    /// <param name="userId">The signer's user identifier.</param>
    /// <param name="reason">The reason of the rejection.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Reject(Guid userId, string reason, DateTimeOffset moment, Guid? actedFor = null)
    {
        if (!IsAwaitingSignatureFrom(actedFor ?? userId))
        {
            throw new DomainException(Texts.T("Документ зараз не очікує Вашого рішення."));
        }

        Refuse(userId, actedFor ?? userId, reason, moment);
    }

    /// <summary>
    /// Agrees with the document without a signature and advances the route.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="comment">What they add, if anything.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Approve(Guid userId, string? comment, DateTimeOffset moment, Guid? actedFor = null)
    {
        var step = actedFor ?? userId;
        if (!IsAwaiting(step, ParticipantRole.Approve))
        {
            throw new DomainException(Texts.T("Документ зараз не очікує Вашого погодження."));
        }

        StepOf(step).MarkApproved(comment, moment);
        Settle(step, userId, moment);

        // Touching the root makes concurrent decisions collide on the optimistic concurrency token, like signatures do.
        UpdatedAt = moment;
        Advance(moment);
        Tell(userId, DocumentProgressStep.Approved);
    }

    /// <summary>
    /// Declines to approve the document: it is refused like by a signer.
    /// </summary>
    /// <param name="userId">The approver.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void DeclineApproval(Guid userId, string reason, DateTimeOffset moment, Guid? actedFor = null)
    {
        if (!IsAwaiting(actedFor ?? userId, ParticipantRole.Approve))
        {
            throw new DomainException(Texts.T("Документ зараз не очікує Вашого погодження."));
        }

        Refuse(userId, actedFor ?? userId, reason, moment);
    }

    /// <summary>
    /// Confirms that a participant has read the document and advances the route.
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <param name="moment">The current moment.</param>
    /// <param name="actedFor">The absent participant they stand in for, or <see langword="null"/>.</param>
    public void Acknowledge(Guid userId, DateTimeOffset moment, Guid? actedFor = null)
    {
        var step = actedFor ?? userId;
        if (!IsAwaiting(step, ParticipantRole.Acknowledge))
        {
            throw new DomainException(Texts.T("Документ зараз не очікує Вашого ознайомлення."));
        }

        StepOf(step).MarkAcknowledged(moment);
        Settle(step, userId, moment);
        UpdatedAt = moment;
        Advance(moment);
        Tell(userId, DocumentProgressStep.Acknowledged);
    }

    /// <summary>
    /// Announces that the document waits for other people than before though nobody decided anything.
    /// </summary>
    /// <param name="actorId">Who caused it (the author when it happened by itself).</param>
    public void AnnounceHandover(Guid actorId) => Raise(new DocumentSigningProgressed(Id, actorId, DocumentProgressStep.HandedOver));

    /// <summary>
    /// Tells people who were asked to act that somebody else did.
    /// </summary>
    /// <param name="actorId">Who acted.</param>
    /// <param name="people">Whom the task was of, too.</param>
    public void AnnounceTaskDone(Guid actorId, IReadOnlyCollection<Guid> people)
    {
        List<Guid> others = [.. people.Where(id => id != actorId).Distinct()];
        if (others.Count > 0)
        {
            Raise(new DocumentTaskTaken(Id, actorId, others));
        }
    }

    /// <summary>
    /// Gives everybody the document waits for now another deadline, later or earlier — also when their stage had none. It
    /// decides nothing for anybody: the route goes on only when they act.
    /// </summary>
    /// <param name="day">The last day (in Kyiv time) they may act on.</param>
    /// <param name="reason">Why it is moved: they are told it.</param>
    /// <param name="userId">Who moves it.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The record of the change, for the caller to keep.</returns>
    public DocumentDeadlineChange MoveDeadline(DateOnly day, string reason, Guid userId, DateTimeOffset moment)
    {
        if (CurrentStage is not { } stage)
        {
            throw new DomainException(Texts.T("Перенести строк можна лише документа, який зараз очікує на рішення учасників."));
        }

        var today = DeadlineRules.DayOf(moment);
        if (day < today || day > today.AddDays(DeadlineRules.MaxDays))
        {
            throw new DomainException(Texts.T("Новий строк має бути не раніше ніж сьогодні й не пізніше ніж за {0} днів.", DeadlineRules.MaxDays));
        }

        var due = DeadlineRules.EndOf(day);
        var waiting = _signers.Where(s => s.Stage == stage && s.Status == SignerStatus.Pending && RouteRules.IsBlocking(s.Role)).ToList();
        var invited = InvitedWaitingOn(stage);
        if (waiting.TrueForAll(s => s.DueAt == due) && invited.TrueForAll(i => i.DueAt == due))
        {
            throw new DomainException(Texts.T("Цей етап уже має такий строк. Оберіть інший день."));
        }

        var change = new DocumentDeadlineChange(Id, stage, userId, waiting.Select(static s => s.DueAt).Concat(invited.Select(static i => i.DueAt)).Max(), due, reason, moment);
        waiting.ForEach(s => s.MoveDeadline(due));
        invited.ForEach(i => i.MoveDeadline(due));

        // Touching the root makes the change collide with a decision made at the same moment.
        UpdatedAt = moment;
        if (!IsInPackage)
        {
            Raise(new DocumentDeadlineMoved(Id, change.Id, userId));
        }

        return change;
    }

    /// <summary>
    /// Moves a completed document to the archive, remembering its state.
    /// </summary>
    public void Archive()
    {
        if (AnnulsDocumentId is not null)
        {
            throw new DomainException(Texts.T("Акт про анулювання архівують лише разом із документом, якого він стосується."));
        }

        if (IsBeingAnnulled)
        {
            throw new DomainException(Texts.T("Триває анулювання документа. Архівувати його можна буде, коли сторони ухвалять рішення."));
        }

        if (!CanBeArchived)
        {
            throw new DomainException(Texts.T("Архівувати можна лише підписаний, погоджений або відхилений документ."));
        }

        ArchivedFrom = Status;
        Status = DocumentStatus.Archived;
    }

    /// <summary>
    /// Takes the document back from the archive into the state it was archived in.
    /// </summary>
    public void Restore()
    {
        if (Status != DocumentStatus.Archived || ArchivedFrom is not { } previous)
        {
            throw new DomainException(Texts.T("Повернути з архіву можна лише архівний документ."));
        }

        Status = previous;
        ArchivedFrom = null;
    }

    /// <summary>
    /// Keeps signatures that were removed from the document as annulled, with their files and the document file they
    /// were made on: the evidence of what someone signed outlives the change.
    /// </summary>
    /// <param name="removed">The removed signatures.</param>
    /// <param name="signedFile">The document file they were made on.</param>
    /// <param name="reason">Why they no longer count.</param>
    /// <param name="at">When.</param>
    public void Annul(IEnumerable<DocumentSignature> removed, StoredFile signedFile, AnnulmentReason reason, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(removed);
        ArgumentNullException.ThrowIfNull(signedFile);
        _annulled.AddRange(removed.Select(s => new AnnulledSignature(s, signedFile, reason, at)));
    }

    /// <summary>
    /// Takes off the seals of a document that is filed under another organization now: the seal of the former one says nothing
    /// for it.
    /// </summary>
    /// <returns>The removed signatures (the whole chain in a cumulative format); the caller keeps them with <see cref="Annul"/>.</returns>
    public IReadOnlyList<DocumentSignature> RemoveSeals()
    {
        EnsureEditable();
        return Detach(_signatures.FindAll(static s => s.Kind == SignatureKind.Seal));
    }

    /// <summary>
    /// Tells whether a stored file is still needed: the document's file, the one last sent to the signers, a signature's or
    /// one kept with an annulled signature.
    /// </summary>
    /// <param name="storageKey">The storage key.</param>
    /// <returns><see langword="true"/> when something still refers to it.</returns>
    public bool Uses(string storageKey)
        => File.StorageKey == storageKey
            || SentVersion?.File.StorageKey == storageKey
            || _signatures.Any(s => s.File.StorageKey == storageKey)
            || _annulled.Any(s => s.File.StorageKey == storageKey || s.SignedFile.StorageKey == storageKey);

    /// <summary>
    /// Ensures that a draft may be deleted.
    /// </summary>
    public void EnsureCanBeDeleted()
    {
        if (IsAnnulmentAct)
        {
            throw new DomainException(Texts.T("Акт про анулювання не можна видалити."));
        }

        if (Status == DocumentStatus.Annulled)
        {
            throw new DomainException(Texts.T("Анульований документ не можна видалити — його можна лише архівувати."));
        }

        if (Status == DocumentStatus.Approved)
        {
            throw new DomainException(Texts.T("Погоджений документ не можна видалити — його можна лише архівувати."));
        }

        if (IsRegistered)
        {
            throw new DomainException(Texts.T("Зареєстрований документ не можна видалити — його можна лише архівувати."));
        }

        if (!CanBeDeleted)
        {
            throw new DomainException(Texts.T("Документ із підписами не можна видалити — його можна лише архівувати."));
        }
    }

    /// <summary>
    /// Whether a signature is the act a participant's step asks for: made for that step, a signature by a signer and a seal
    /// by whoever is asked for it.
    /// </summary>
    /// <param name="signature">The signature.</param>
    /// <param name="step">The step.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    private static bool Fulfils(DocumentSignature signature, DocumentSigner step)
        => signature.StepUserId == step.UserId && RouteRules.RoleOf(signature.Kind) == step.Role;

    /// <summary>
    /// Puts the steps of a route in place of the present ones, when they differ.
    /// </summary>
    /// <param name="steps">The steps in order.</param>
    /// <param name="admittedAt">When a person the route did not name yet is admitted.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The removed signatures.</returns>
    private List<DocumentSignature> ChangeRoute(List<RouteStep> steps, Func<Guid, DateTimeOffset> admittedAt, DateTimeOffset moment)
    {
        KeepSentVersion();
        if (!RouteSteps().SequenceEqual(steps))
        {
            KeepRefusals();
            var previous = _signers.ConvertAll(static s => s.UserId);
            LayRoute(steps, admittedAt, moment);
            Withhold(previous);
        }

        // Someone who stays on the route but is no longer asked to sign (or seal) it has no place for a signature on it either.
        return Detach(_signatures.FindAll(s => !_signers.Exists(p => Fulfils(s, p)) && !_invited.Exists(i => i.Id == s.StepUserId)));
    }

    /// <summary>
    /// Takes signatures off the document: in a cumulative format every later signature file contains the removed one, so the
    /// whole chain goes.
    /// </summary>
    /// <param name="removed">The signatures that stop counting.</param>
    /// <returns>All the removed signatures.</returns>
    private List<DocumentSignature> Detach(List<DocumentSignature> removed)
    {
        if (removed.Count > 0 && FirstSignature is { } first && SignatureChain.IsCumulative(first.Format))
        {
            removed = [.. _signatures];
        }

        _signatures.RemoveAll(removed.Contains);
        return removed;
    }

    /// <summary>
    /// The first stage that still waits for somebody.
    /// </summary>
    /// <returns>The stage, or <see langword="null"/> when everyone acted.</returns>
    private int? FirstWaitingStage()
        => _signers.Where(static s => s.Status == SignerStatus.Pending && RouteRules.IsBlocking(s.Role)).Select(static s => (int?)s.Stage)
            .Concat(_addresses.Where(static a => a.ResolvedAt is null && RouteRules.IsBlocking(a.Role)).Select(static a => (int?)a.Stage))
            .Concat(_invited.Where(static i => i.Status == SignerStatus.Pending).Select(static i => (int?)i.Stage))
            .Min();

    /// <summary>
    /// The step of a participant the document waits for (a person is on a route once).
    /// </summary>
    /// <param name="userId">The participant.</param>
    /// <returns>The step.</returns>
    private DocumentSigner StepOf(Guid userId) => _signers.First(s => s.UserId == userId && s.Status == SignerStatus.Pending);

    /// <summary>
    /// Moves the route on after a decision. The route of a document in a package waits until the package moves all of its
    /// documents together (<see cref="DocumentPackage"/>).
    /// </summary>
    /// <param name="moment">The current moment.</param>
    private void Advance(DateTimeOffset moment)
    {
        if (IsInPackage)
        {
            WaitsForPackage = true;
            return;
        }

        GoTo(FirstWaitingStage(), moment);
    }

    /// <summary>
    /// Opens the stages up to the given one — whoever is only told of the document is told as their stage opens, and the
    /// days of a stage's limit run for the others from then on — and completes the route when nobody is left to act: signed when it has signers (or a seal), else approved.
    /// </summary>
    /// <param name="current">The first stage that waits for somebody (in a package: of any of its documents), or <see langword="null"/>.</param>
    /// <param name="moment">The current moment.</param>
    private void GoTo(int? current, DateTimeOffset moment)
    {
        WaitsForPackage = current is not null && FirstWaitingStage() != current;
        foreach (var step in _signers.Where(s => s.Role == ParticipantRole.Inform && s.Status == SignerStatus.Pending && (current is null || s.Stage <= current)))
        {
            step.MarkInformed(moment);
        }

        foreach (var step in _signers.Where(s => s.Stage == current && s.Status == SignerStatus.Pending && s.WaitingSince is null))
        {
            step.Open(moment);
        }

        foreach (var invited in InvitedWaitingOn(current).Where(static i => i.WaitingSince is null))
        {
            invited.Open(moment);
        }

        // The people who are only told of the document may be found after the route has come to its end.
        if (current is null && Status == DocumentStatus.InSigning)
        {
            Status = _invited.Count > 0 || _signers.Exists(static s => RouteRules.ActsWithKey(s.Role)) ? DocumentStatus.Signed : DocumentStatus.Approved;
            CompletedAt = moment;
        }
    }

    /// <summary>
    /// Ends what others were asked besides whoever acted: the rest of a group, and the participant whose substitute did.
    /// In a package they are told once, by the package.
    /// </summary>
    /// <param name="stepUserId">The participant whose step is decided.</param>
    /// <param name="actorId">Who decided it.</param>
    /// <param name="moment">The current moment.</param>
    private void Settle(Guid stepUserId, Guid actorId, DateTimeOffset moment)
    {
        var step = _signers.First(s => s.UserId == stepUserId);
        step.TakeActor(actorId);
        var others = step.AddressId is { } address ? _signers.Where(s => s.AddressId == address && s.Status == SignerStatus.Pending).ToList() : [];
        others.ForEach(s => s.Supersede(actorId, moment));
        if (!IsInPackage)
        {
            AnnounceTaskDone(actorId, [stepUserId, .. others.Select(static s => s.UserId)]);
        }
    }

    /// <summary>
    /// Writes the steps of a new route. A signature made on a step the new route addresses to the same position or group
    /// keeps its signer on it.
    /// </summary>
    /// <param name="steps">The steps.</param>
    /// <param name="admittedAt">When a person the route did not name yet is admitted.</param>
    /// <param name="moment">The current moment.</param>
    private void LayRoute(List<RouteStep> steps, Func<Guid, DateTimeOffset> admittedAt, DateTimeOffset moment)
    {
        var admitted = _signers.Where(static s => s.AddressId is null).ToDictionary(static s => s.UserId, static s => s.AdmittedAt);
        var signed = _signers
            .Where(s => s.AddressId is not null && s.Role == ParticipantRole.Sign && _signatures.Exists(x => x.StepUserId == s.UserId))
            .Select(s => (s.UserId, _addresses.First(a => a.Id == s.AddressId).Address))
            .ToList();
        _signers.Clear();
        _addresses.Clear();
        LayInvited(steps);
        foreach (var step in steps.Where(static s => s.Invitee is null))
        {
            if (step.Address is null)
            {
                _signers.Add(new DocumentSigner(Id, step, admitted.TryGetValue(step.UserId, out var at) ? at : admittedAt(step.UserId)));
            }
            else
            {
                _addresses.Add(new DocumentRouteAddress(Id, step));
            }
        }

        foreach (var address in _addresses.Where(static a => a.Role == ParticipantRole.Sign))
        {
            List<Guid> kept = [.. signed.Where(s => s.Address == address.Address && !_signers.Exists(x => x.UserId == s.UserId)).Select(static s => s.UserId)];
            if (kept.Count > 0)
            {
                address.Resolve(moment);
                AddAddressees(address, kept, moment);
            }
        }
    }

    /// <summary>
    /// Puts people on the route for a step addressed to a position or a group, after everybody it holds.
    /// </summary>
    /// <param name="address">The step.</param>
    /// <param name="people">The people.</param>
    /// <param name="moment">When they are admitted.</param>
    private void AddAddressees(DocumentRouteAddress address, IEnumerable<Guid> people, DateTimeOffset moment)
    {
        var order = Math.Max(_signers.Max(static s => (int?)s.Order) ?? 0, Math.Max(_addresses.Max(static a => a.Order), _invited.Max(static i => (int?)i.Order) ?? 0));
        foreach (var person in people)
        {
            order++;
            _signers.Add(new DocumentSigner(Id, new RouteStep(person, address.Role, address.Stage, order, address.DaysLimit), moment, address.Id));
        }
    }

    /// <summary>
    /// Takes off the route whoever a position or a group led to, but for those whose signatures stand: the next sending
    /// finds the people anew.
    /// </summary>
    private void ForgetAddressees()
    {
        _signers.RemoveAll(s => s.AddressId is not null && !(s.Role == ParticipantRole.Sign && _signatures.Exists(x => x.StepUserId == s.UserId)));
        foreach (var address in _addresses.Where(a => !_signers.Exists(s => s.AddressId == a.Id)))
        {
            address.Reset();
        }
    }

    /// <summary>
    /// Whoever is taken off the route keeps no word of the document in what told them of it (audit OBJ-07).
    /// </summary>
    /// <param name="previous">Who was on the route before the change.</param>
    private void Withhold(IEnumerable<Guid> previous)
    {
        var withheld = previous.Except(_signers.Select(static s => s.UserId)).Where(id => id != AuthorId).ToList();
        if (withheld.Count > 0)
        {
            Raise(new ItemWithheld(Id, withheld));
        }
    }

    /// <summary>
    /// Stops the route on a participant's refusal.
    /// </summary>
    /// <param name="userId">Who refuses.</param>
    /// <param name="stepUserId">The participant whose step it is.</param>
    /// <param name="reason">The reason.</param>
    /// <param name="moment">The current moment.</param>
    private void Refuse(Guid userId, Guid stepUserId, string reason, DateTimeOffset moment)
    {
        if (FindInvited(stepUserId) is { } invited)
        {
            invited.MarkRejected(reason, moment);
        }
        else
        {
            var refused = StepOf(stepUserId);
            refused.MarkRejected(reason, moment);
            refused.TakeActor(userId);
            if (!IsInPackage)
            {
                AnnounceTaskDone(userId, AskedWith(stepUserId));
            }
        }

        EndSigning(userId);
        Halt(moment);
        Tell(userId, DocumentProgressStep.Refused);
    }

    /// <summary>
    /// Ends the route without its end: nobody is waited for any more.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    private void Halt(DateTimeOffset moment)
    {
        UpdatedAt = moment;
        WaitsForPackage = false;
        Status = DocumentStatus.Rejected;
        CompletedAt = moment;
        foreach (var step in _signers.Where(static s => s.Status == SignerStatus.Pending))
        {
            step.Close();
        }

        foreach (var invited in _invited.Where(static i => i.Status == SignerStatus.Pending))
        {
            invited.Close();
        }
    }

    /// <summary>
    /// Ends the signing turn, whoever held it.
    /// </summary>
    private void ClearSigningTurn()
    {
        SigningTurnUserId = null;
        SigningTurnStartedAt = null;
        SigningTurnExpiresAt = null;
    }

    /// <summary>
    /// Throws while another person holds the signing turn.
    /// </summary>
    /// <param name="userId">Who changes the document.</param>
    /// <param name="moment">The current moment.</param>
    private void EnsureNobodyElseSigns(Guid userId, DateTimeOffset moment)
    {
        if (IsSigningTurnHeldByOther(userId, moment))
        {
            throw new DomainException(Texts.T("Зараз документ підписує підписант. Зачекайте, поки він завершить."));
        }
    }

    /// <summary>
    /// Keeps the document as its signers were sent it, before the first change of one that came back from them: refused, or
    /// withdrawn after an earlier version was signed (whose signers still see the document). A draft nobody was sent, or
    /// one withdrawn and closed to everybody, has nobody to keep it for.
    /// </summary>
    private void KeepSentVersion()
    {
        if (SentVersion is null && (Status == DocumentStatus.Rejected || _annulled.Count > 0))
        {
            SentVersion = new SentVersion(this);
        }
    }

    /// <summary>
    /// Keeps the refusals of the route that is about to change or to begin again.
    /// </summary>
    private void KeepRefusals()
    {
        _refusals.AddRange(_signers.Where(static s => s.Status == SignerStatus.Rejected).Select(static s => new DocumentRefusal(s)));
        _refusals.AddRange(_invited.Where(static i => i.Status == SignerStatus.Rejected).Select(static i => new DocumentRefusal(i)));
    }

    /// <summary>
    /// Throws when the document is not in the expected state.
    /// </summary>
    /// <param name="expected">The expected state.</param>
    /// <param name="message">The user-facing error message.</param>
    private void EnsureStatus(DocumentStatus expected, string message)
    {
        if (Status != expected)
        {
            throw new DomainException(message);
        }
    }

    /// <summary>
    /// Throws when the document may not be changed.
    /// </summary>
    private void EnsureEditable()
    {
        if (!IsEditable)
        {
            throw new DomainException(Texts.T("Змінювати можна лише чернетку або відхилений документ."));
        }
    }
}
