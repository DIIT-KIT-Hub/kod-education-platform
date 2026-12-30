using ODC.Modules.Documents.Contracts.Dtos;
using ODC.Modules.Documents.Contracts.Events;
using ODC.Modules.Documents.Documents.Deadlines.Domain;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <content>
/// The place of a document in a package: a main document with its annexes, which share one route and move along it
/// together (<see cref="DocumentPackage"/>).
/// </content>
public sealed partial class Document
{
    /// <summary>
    /// The largest number of annexes a document has.
    /// </summary>
    public const int MaxAnnexes = 20;

    /// <summary>
    /// Gets the main document of an annex, or <see langword="null"/> for a document of its own.
    /// </summary>
    public Guid? PackageId { get; private set; }

    /// <summary>
    /// Gets the 1-based place of an annex among the annexes of its main document.
    /// </summary>
    public int? PackageOrder { get; private set; }

    /// <summary>
    /// Gets how many annexes the document has. It changes with them, so two changes of one package collide on the version of
    /// the main document.
    /// </summary>
    public int AnnexCount { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the route of the document stands still until the other documents of its package reach
    /// the same place: nobody is waited for on this document meanwhile.
    /// </summary>
    public bool WaitsForPackage { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the document is an annex of another one.
    /// </summary>
    public bool IsAnnex => PackageId is not null;

    /// <summary>
    /// Gets a value indicating whether the document belongs to a package, as its main document or as an annex.
    /// </summary>
    public bool IsInPackage => IsAnnex || AnnexCount > 0;

    /// <summary>
    /// Makes the document an annex of a main one: it takes the unit, the route and the signature from it.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="order">Its place among the annexes.</param>
    /// <param name="moment">The current moment.</param>
    internal void Join(Document main, int order, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(main);
        if (IsInPackage || main.IsAnnex || main.Id == Id)
        {
            throw new DomainException(Texts.T("Додаток не може мати власних додатків."));
        }

        if (main._invited.Count > 0)
        {
            throw new DomainException(NoInvitedInPackageMessage());
        }

        PackageId = main.Id;
        PackageOrder = order;
        Follow(main, moment);
    }

    /// <summary>
    /// Takes the document out of its package: it is a document of its own from now on.
    /// </summary>
    internal void Leave()
    {
        EnsureEditable();
        PackageId = null;
        PackageOrder = null;
    }

    /// <summary>
    /// Moves an annex to another place among the annexes.
    /// </summary>
    /// <param name="order">The 1-based place.</param>
    internal void MoveTo(int order)
    {
        EnsureEditable();
        PackageOrder = order;
    }

    /// <summary>
    /// Records how many annexes the document has. One that came back from its signers is kept as they were sent it first:
    /// whoever sees it so is told only of the annexes sent with it, not of those added or removed since.
    /// </summary>
    /// <param name="count">Their number.</param>
    internal void CountAnnexes(int count)
    {
        EnsureEditable();
        KeepSentVersion();
        AnnexCount = count;
    }

    /// <summary>
    /// Takes the unit, the route and the signature of the main document. Whoever the route already named keeps their
    /// admission, and anybody else gets the one the main document gave them: an annex added later lets nobody back in.
    /// </summary>
    /// <param name="main">The main document.</param>
    /// <param name="moment">The current moment.</param>
    internal void Follow(Document main, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(main);
        EnsureEditable();
        KeepSentVersion();
        OrganizationUnitId = main.OrganizationUnitId;

        // The positions and groups the route is addressed to are copied, not the people they led to: those are found for the
        // whole package when its route reaches the step.
        var admitted = main._signers.Where(static s => s.AddressId is null).ToDictionary(static s => s.UserId, static s => s.AdmittedAt);
        Annul(ChangeRoute(main.RouteSteps(), userId => admitted[userId], moment), File, AnnulmentReason.RouteChanged, moment);
        SetConditionalStages(main.ConditionalStages);
        _conditionsDecided = main._conditionsDecided;

        // An annex that cannot be signed like the main document (no PDF under PAdES) gets the default of its own type, which
        // for recipients in the EU is one they can read too.
        var shared = SignatureChain.IsCumulative(main.SignatureFormat) && (main.SignatureFormat != SignatureFormat.PAdES || File.IsPdf);
        var format = shared ? main.SignatureFormat : SignatureChain.DefaultFormat(File.IsPdf, main.SignatureInternational);
        var level = shared ? main.SignatureLevel : SignatureChain.DefaultLevelOf(format);
        Annul(SetSignatureProfile(format, shared ? main.SignaturePackaging : SignatureChain.DefaultPackaging, level, main.SignatureInternational), File, AnnulmentReason.FormatChanged, moment);
    }

    /// <summary>
    /// Takes the values of the main document's own fields, for an annex of the same type nobody has filled in yet.
    /// </summary>
    /// <param name="main">The main document.</param>
    internal void CopyFields(Document main)
    {
        ArgumentNullException.ThrowIfNull(main);
        EnsureEditable();
        Fields = [.. main.Fields];
    }

    /// <summary>
    /// The stage of the route the document itself has reached, whatever the rest of its package did.
    /// </summary>
    /// <returns>The stage, or <see langword="null"/> when nobody is left to act on it.</returns>
    internal int? OwnStage() => FirstWaitingStage();

    /// <summary>
    /// The route as its author wrote it: the people named on it and the steps addressed to positions and groups, without
    /// the people those led to.
    /// </summary>
    /// <returns>The steps in route order.</returns>
    internal List<RouteStep> RouteSteps()
    {
        var steps = _signers.Where(static s => s.AddressId is null).Select(static s => new RouteStep(s.UserId, s.Role, s.Stage, s.Order, s.DaysLimit)).ToList();
        steps.AddRange(_addresses.Select(static a => new RouteStep(Guid.Empty, a.Role, a.Stage, a.Order, a.DaysLimit, a.Address)));
        steps.AddRange(_invited.Select(static i => new RouteStep(Guid.Empty, ParticipantRole.Sign, i.Stage, i.Order, i.DaysLimit, Invitee: i.Invitee)));
        steps.Sort(static (a, b) => a.Order.CompareTo(b.Order));
        return steps;
    }

    /// <summary>
    /// Whether a signature that stands is what a place on the route asks for.
    /// </summary>
    /// <param name="place">The place of a person.</param>
    /// <returns><see langword="true"/> when the next sending asks nothing of them on this document.</returns>
    internal bool IsSignedBy(RouteParticipant place)
        => _signatures.Exists(s => s.StepUserId == place.UserId && RouteRules.RoleOf(s.Kind) == place.Role);

    /// <summary>
    /// The steps addressed to positions and groups up to a stage whose people are not known yet.
    /// </summary>
    /// <param name="stage">The stage the package has reached, or <see langword="null"/> at the end of its route.</param>
    /// <returns>The steps in route order; none while the document is not with its participants.</returns>
    internal IReadOnlyList<DocumentRouteAddress> UnknownUpTo(int? stage)
        => IsSent ? [.. _addresses.Where(a => a.ResolvedAt is null && (stage is null || a.Stage <= stage)).OrderBy(static a => a.Order)] : [];

    /// <summary>
    /// Whether the route may go on with these people on a step addressed to a position or a group: somebody of them is not
    /// on the route yet, or has already done there what the step asks. Whoever is only told of the document is never waited for.
    /// </summary>
    /// <param name="address">The step.</param>
    /// <param name="people">Who holds the position or belongs to the group, and may act in the role.</param>
    /// <returns><see langword="true"/> when the step does not have to wait for somebody else.</returns>
    internal bool CanFill(DocumentRouteAddress address, IReadOnlyCollection<Guid> people)
        => !RouteRules.IsBlocking(address.Role)
            || FindDone(address, people) is not null
            || people.Any(id => !_signers.Exists(s => s.UserId == id));

    /// <summary>
    /// Puts on the route the people a step addressed to a position or a group leads to; the first of them to act does it
    /// for all. A person the route names already is not put on it twice: when they have done there what this step asks, the
    /// step is done, too. The package moves the route on afterwards.
    /// </summary>
    /// <param name="address">The step.</param>
    /// <param name="people">Who holds the position or belongs to the group, and may act in the role.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Who was put on the route.</returns>
    internal List<Guid> Fill(DocumentRouteAddress address, IReadOnlyCollection<Guid> people, DateTimeOffset moment)
    {
        var added = FindDone(address, people) is null
            ? people.Distinct().Where(id => !_signers.Exists(s => s.UserId == id)).ToList()
            : [];
        address.Resolve(moment);
        AddAddressees(address, added, moment);
        UpdatedAt = moment;
        return added;
    }

    /// <summary>
    /// Puts on the route the people a step was filled with on another document of the package while somebody has already
    /// signed this one for it: they have nothing left to do here, but see the whole package like everybody it is asked of.
    /// </summary>
    /// <param name="step">The step as its author wrote it.</param>
    /// <param name="added">Who was put on the route of another document for it.</param>
    /// <param name="people">Everybody the step leads to.</param>
    /// <param name="moment">The current moment.</param>
    internal void Cover(RouteAddress step, IReadOnlyCollection<Guid> added, IReadOnlyCollection<Guid> people, DateTimeOffset moment)
    {
        var missing = added.Where(id => !_signers.Exists(s => s.UserId == id)).ToList();
        if (missing.Count == 0 || _addresses.Find(a => a.Address == step) is not { } address)
        {
            return;
        }

        var done = _signers.Find(s => s.AddressId == address.Id && s.Status == SignerStatus.Signed)
            ?? FindDone(address, people);
        if (done is null)
        {
            return;
        }

        AddAddressees(address, missing, moment);
        _signers.FindAll(s => missing.Contains(s.UserId)).ForEach(s => s.Supersede(done.SubstituteId ?? done.UserId, moment));
        UpdatedAt = moment;
    }

    /// <summary>
    /// Marks that nobody can act on a step addressed to a position or a group.
    /// </summary>
    /// <param name="step">The step as its author wrote it.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>Whether this is news.</returns>
    internal bool MarkUnfilled(RouteAddress step, DateTimeOffset moment)
        => _addresses.Find(a => a.ResolvedAt is null && a.Address == step) is { } address && address.MarkUnfilled(moment);

    /// <summary>
    /// Tells the author and those who manage documents that nobody can act on a step the route has reached.
    /// </summary>
    /// <param name="name">What the step is called.</param>
    internal void TellOfUnfilled(string name) => Raise(new DocumentStepUnfilled(Id, name));

    /// <summary>
    /// Gives a participant's place on the route to another person. The role, the stage and the deadline stay.
    /// </summary>
    /// <param name="fromId">The participant, who decided nothing here.</param>
    /// <param name="toId">The person asked from now on.</param>
    /// <param name="moment">The current moment.</param>
    internal void HandOver(Guid fromId, Guid toId, DateTimeOffset moment)
    {
        _signers.First(s => s.UserId == fromId && s.Status is SignerStatus.Pending or SignerStatus.Superseded).Reassign(toId, moment);
        Withhold([fromId]);

        // Touching the root makes the replacement collide with a decision made at the same moment, and a form of the author
        // opened before it names a route the document no longer has.
        UpdatedAt = moment;
        Revise();
    }

    /// <summary>
    /// Everybody a step is asked of: the participant, and the others of the position or the group they act for.
    /// </summary>
    /// <param name="stepUserId">The participant.</param>
    /// <returns>The people, the participant first.</returns>
    internal List<Guid> AskedWith(Guid stepUserId)
    {
        var address = _signers.Find(s => s.UserId == stepUserId)?.AddressId;
        return [stepUserId, .. _signers.Where(s => address is not null && s.AddressId == address && s.UserId != stepUserId).Select(static s => s.UserId)];
    }

    /// <summary>
    /// Moves the route to where the whole package is.
    /// </summary>
    /// <param name="stage">The first stage that waits for somebody on any document of the package, or <see langword="null"/>.</param>
    /// <param name="moment">The current moment.</param>
    internal void MoveWithPackage(int? stage, DateTimeOffset moment) => GoTo(stage, moment);

    /// <summary>
    /// Stops the route because a participant who has already signed this document refused another one of its package.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void StopWithPackage(DateTimeOffset moment)
    {
        ClearSigningTurn();
        Halt(moment);
    }

    /// <summary>
    /// Moves the document to the archive with its package, whatever its own state: the package decides whether it may.
    /// </summary>
    internal void ArchiveWithPackage()
    {
        ArchivedFrom = Status;
        Status = DocumentStatus.Archived;
    }

    /// <summary>
    /// Changes the version of the document, so that changes of one package made at the same moment collide on it.
    /// </summary>
    /// <param name="moment">The current moment.</param>
    internal void Touch(DateTimeOffset moment) => UpdatedAt = moment;

    /// <summary>
    /// Counts a saved change of what the author writes in the document's form: once per save, so whoever saved it knows the
    /// revision they left behind.
    /// </summary>
    internal void Revise() => Revision++;

    /// <summary>
    /// Tells of a step of the whole package, once, by its main document.
    /// </summary>
    /// <param name="userId">Who made it.</param>
    /// <param name="step">The step.</param>
    internal void TellOfPackage(Guid userId, DocumentProgressStep step) => Raise(new DocumentSigningProgressed(Id, userId, step));

    /// <summary>
    /// Records that the deadline of the whole package moved, by its main document (which may wait for nobody itself).
    /// </summary>
    /// <param name="stage">The stage of the package.</param>
    /// <param name="previous">The former deadline.</param>
    /// <param name="day">The new last day.</param>
    /// <param name="reason">Why.</param>
    /// <param name="userId">Who moves it.</param>
    /// <param name="moment">The current moment.</param>
    /// <returns>The record of the change.</returns>
    internal DocumentDeadlineChange NoteDeadline(int stage, DateTimeOffset? previous, DateOnly day, string reason, Guid userId, DateTimeOffset moment)
    {
        UpdatedAt = moment;
        return new DocumentDeadlineChange(Id, stage, userId, previous, DeadlineRules.EndOf(day), reason, moment);
    }

    /// <summary>
    /// Tells that the deadline of the whole package moved.
    /// </summary>
    /// <param name="change">The record of the change on this document.</param>
    internal void TellOfDeadline(DocumentDeadlineChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        Raise(new DocumentDeadlineMoved(Id, change.Id, change.UserId));
    }

    /// <summary>
    /// The person among some who has already done on the route what a step asks.
    /// </summary>
    /// <param name="address">The step.</param>
    /// <param name="people">The people the step leads to.</param>
    /// <returns>Their place on the route, or <see langword="null"/>.</returns>
    private DocumentSigner? FindDone(DocumentRouteAddress address, IReadOnlyCollection<Guid> people)
        => _signers.Find(s => people.Contains(s.UserId) && s.Role == address.Role && s.Status is SignerStatus.Signed or SignerStatus.Approved or SignerStatus.Acknowledged);

    /// <summary>
    /// Tells of a step of the route; the steps of a package are told of by the package (<see cref="TellOfPackage"/>).
    /// </summary>
    /// <param name="userId">Who made it.</param>
    /// <param name="step">The step.</param>
    private void Tell(Guid userId, DocumentProgressStep step)
    {
        if (!IsInPackage)
        {
            Raise(new DocumentSigningProgressed(Id, userId, step, FindInvited(userId) is not null));
        }
    }
}
