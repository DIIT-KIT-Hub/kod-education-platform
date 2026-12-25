using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.SavedRoutes.Domain;

/// <summary>
/// A route kept under a name, so an author does not put the same people together for every document (aggregate
/// root). It is a recipe, not a link: a document made with it gets a route of its own
/// (<see cref="Document.SetRoute"/>), so a later change here changes no document. A personal route is its owner's
/// alone; a shared one is seen by every author of the organization and kept by those who manage documents.
/// </summary>
public sealed class SavedRoute : AuditableEntity
{
    /// <summary>
    /// Maximum length of <see cref="Name"/>.
    /// </summary>
    public const int NameMaxLength = 100;

    /// <summary>
    /// How many personal routes one person may keep.
    /// </summary>
    public const int MaxPersonal = 50;

    /// <summary>
    /// How many shared routes an organization may keep.
    /// </summary>
    public const int MaxShared = 100;

    /// <summary>
    /// The people of the route.
    /// </summary>
    private readonly List<SavedRouteSigner> _signers = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SavedRoute"/> class.
    /// </summary>
    /// <param name="ownerId">Who keeps the route.</param>
    /// <param name="name">The name.</param>
    /// <param name="isShared">Whether every author of the organization uses it.</param>
    public SavedRoute(Guid ownerId, string name, bool isShared)
    {
        OwnerId = ownerId;
        Name = Guard.Text(name, NameMaxLength, "Назва");
        IsShared = isShared;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SavedRoute"/> class for EF Core materialization.
    /// </summary>
    private SavedRoute()
    {
        Name = string.Empty;
    }

    /// <summary>
    /// Gets the name (unique among the owner's personal routes, or among the shared ones).
    /// </summary>
    public string Name { get; private set; }

    /// <summary>
    /// Gets the identifier of the person who keeps a personal route (of a shared one: who shared it).
    /// </summary>
    public Guid OwnerId { get; private set; }

    /// <summary>
    /// Gets the person who keeps the route.
    /// </summary>
    public Member? Owner { get; private set; }

    /// <summary>
    /// Gets a value indicating whether every author of the organization uses the route.
    /// </summary>
    public bool IsShared { get; private set; }

    /// <summary>
    /// Gets the signature format, or <see langword="null"/> when each document takes the one of its file
    /// (<see cref="SignatureChain.DefaultFormat"/>). The format, the packaging and the level are chosen together or not at all.
    /// </summary>
    public SignatureFormat? SignatureFormat { get; private set; }

    /// <summary>
    /// Gets the packaging of the signatures, or <see langword="null"/> without a chosen format.
    /// </summary>
    public SignaturePackaging? SignaturePackaging { get; private set; }

    /// <summary>
    /// Gets the signature level, or <see langword="null"/> without a chosen format.
    /// </summary>
    public string? SignatureLevel { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the route is for recipients in the EU (<see cref="Document.SignatureInternational"/>).
    /// </summary>
    public bool SignatureInternational { get; private set; }

    /// <summary>
    /// Gets the type of the documents a shared route is written for, or <see langword="null"/> for any: the conditions of its stages may
    /// then ask of the type's own fields.
    /// </summary>
    public Guid? ForTypeId { get; private set; }

    /// <summary>
    /// Gets the stages that have conditions (only of a shared route).
    /// </summary>
    public IReadOnlyList<ConditionalStage> ConditionalStages { get; private set; } = [];

    /// <summary>
    /// Gets the people of the route (<see cref="SavedRouteSigner.Order"/> and <see cref="SavedRouteSigner.Stage"/> say when they act).
    /// </summary>
    public IReadOnlyCollection<SavedRouteSigner> Signers => _signers;

    /// <summary>
    /// What the keeper of a route hears whose condition asks of a field of no type.
    /// </summary>
    /// <returns>The message.</returns>
    public static string NeedsTypeMessage() => Texts.T("Оберіть вид документа, для якого цей маршрут: умова етапу стосується поля цього виду.");

    /// <summary>
    /// What the owner of a personal route hears whose stage has a condition.
    /// </summary>
    /// <returns>The refusal.</returns>
    public static string OnlySharedMessage() => Texts.T("Умови етапів має лише базовий маршрут організації. Приберіть умови або зробіть маршрут базовим.");

    /// <summary>
    /// Renames the route, or keeps its name.
    /// </summary>
    /// <param name="name">The name.</param>
    public void Rename(string name) => Name = Guard.Text(name, NameMaxLength, "Назва");

    /// <summary>
    /// Shares the route with the organization, or takes it back to a personal one: that of the person who does it, so
    /// it never comes back into the list of someone who shared it long ago.
    /// </summary>
    /// <param name="isShared">Whether every author uses it.</param>
    /// <param name="byUserId">Who changes it.</param>
    public void Share(bool isShared, Guid byUserId)
    {
        if (IsShared && !isShared)
        {
            OwnerId = byUserId;
        }

        IsShared = isShared;
    }

    /// <summary>
    /// Says which documents the route is written for.
    /// </summary>
    /// <param name="typeId">The type, or <see langword="null"/> for any. A personal route has none.</param>
    public void WriteFor(Guid? typeId) => ForTypeId = IsShared ? typeId : null;

    /// <summary>
    /// Sets the stages with their people, by the rules of a document's route (<see cref="Document.SetRoute"/>) — but a
    /// saved route always asks something of somebody. Only a shared route has conditional stages; <see cref="WriteFor"/> is called
    /// before.
    /// </summary>
    /// <param name="stages">The stages in order.</param>
    public void SetStages(IReadOnlyList<RouteStage> stages)
    {
        var steps = RouteRules.Lay(stages);
        if (!steps.Exists(static s => RouteRules.IsBlocking(s.Role)))
        {
            throw new DomainException(RouteRules.NobodyActsMessage());
        }

        // Their data belongs to one document.
        if (steps.Exists(static s => s.Invitee is not null))
        {
            throw new DomainException(Texts.T("Зовнішніх підписантів не можна зберегти в маршруті: їх додають до кожного документа окремо."));
        }

        var conditional = StageConditions.Of(stages);
        if (conditional.Count > 0 && !IsShared)
        {
            throw new DomainException(OnlySharedMessage());
        }

        if (ForTypeId is null && conditional.Any(static c => c.Conditions.Any(StageConditions.NeedsType)))
        {
            throw new DomainException(NeedsTypeMessage());
        }

        if (!ConditionalStages.SequenceEqual(conditional))
        {
            ConditionalStages = conditional;
        }

        if (_signers.OrderBy(static s => s.Order).Select(static s => new RouteStep(s.UserId, s.Role, s.Stage, s.Order, s.DaysLimit, s.Address)).SequenceEqual(steps))
        {
            return;
        }

        _signers.Clear();
        _signers.AddRange(steps.Select(step => new SavedRouteSigner(Id, step)));
    }

    /// <summary>
    /// Sets the signature every signer makes, or leaves it to the file of each document. Only a cumulative format may
    /// be chosen, like for a new document (<see cref="Document.SetSignatureProfile"/>). Whether the file suits it (PAdES
    /// needs a PDF) is decided when a document is made.
    /// </summary>
    /// <param name="format">The format, or <see langword="null"/> to leave the whole signature to the file.</param>
    /// <param name="packaging">The packaging, or <see langword="null"/> for the default one.</param>
    /// <param name="level">The level, or <see langword="null"/> for the format's default.</param>
    /// <param name="international">Whether the documents go to recipients in the EU; such a route names its format.</param>
    public void SetSignature(SignatureFormat? format, SignaturePackaging? packaging, string? level, bool international = false)
    {
        if (format is null && packaging is null && level is null && !international)
        {
            SignatureInternational = false;
            (SignatureFormat, SignaturePackaging, SignatureLevel) = (null, null, null);
            return;
        }

        if (format is not { } chosen || !Enum.IsDefined(chosen) || !SignatureChain.IsCumulative(chosen))
        {
            throw new DomainException(Texts.T("Оберіть формат, у якому підписи всіх підписантів збираються в одному файлі: CAdES, PAdES або ASiC-E."));
        }

        level ??= SignatureChain.DefaultLevelOf(chosen);
        if (!SignatureChain.IsLevelOf(chosen, level))
        {
            throw new DomainException(Texts.T("Оберіть рівень підпису, який відповідає обраному формату."));
        }

        var wrapped = packaging ?? SignatureChain.DefaultPackaging;
        if (!Enum.IsDefined(wrapped))
        {
            throw new DomainException(Texts.T("Оберіть розміщення підпису: окремо від даних або разом з даними."));
        }

        if (international && !SignatureChain.IsInternational(chosen, level))
        {
            throw new DomainException(SignatureChain.NotInternationalMessage());
        }

        SignatureFormat = chosen;
        SignaturePackaging = SignatureChain.PackagingOf(chosen, wrapped);
        SignatureLevel = level;
        SignatureInternational = international;
    }
}
