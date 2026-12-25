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
    /// Records how many annexes the document has.
    /// </summary>
    /// <param name="count">Their number.</param>
    internal void CountAnnexes(int count)
    {
        EnsureEditable();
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

        var admitted = main._signers.ToDictionary(static s => s.UserId, static s => s.AdmittedAt);
        List<RouteStep> steps = [.. main._signers.OrderBy(static s => s.Order).Select(static s => new RouteStep(s.UserId, s.Role, s.Stage, s.Order, s.DaysLimit))];
        Annul(LayRoute(steps, userId => admitted[userId]), File, AnnulmentReason.RouteChanged, moment);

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
    /// Tells of a step of the route; the steps of a package are told of by the package (<see cref="TellOfPackage"/>).
    /// </summary>
    /// <param name="userId">Who made it.</param>
    /// <param name="step">The step.</param>
    private void Tell(Guid userId, DocumentProgressStep step)
    {
        if (!IsInPackage)
        {
            Raise(new DocumentSigningProgressed(Id, userId, step));
        }
    }
}
