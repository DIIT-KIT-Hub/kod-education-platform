using ODC.Modules.Documents.Documents.Domain;
using ODC.Platform.Shared.Domain.Users;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.SavedRoutes.Domain;

/// <summary>
/// A signing route kept under a name, so an author does not put the same people together for every document (aggregate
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
    /// Gets the signing order.
    /// </summary>
    public SigningMode SigningMode { get; private set; }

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
    /// Gets the people of the route (<see cref="SavedRouteSigner.Order"/> says in which order they sign).
    /// </summary>
    public IReadOnlyCollection<SavedRouteSigner> Signers => _signers;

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
    /// Sets the people and the order they sign in, by the rules of a document's route (<see cref="Document.SetRoute"/>) —
    /// but a saved route names at least one person.
    /// </summary>
    /// <param name="signerIds">The signers in signing order.</param>
    /// <param name="mode">The signing order mode.</param>
    public void SetSigners(IReadOnlyList<Guid> signerIds, SigningMode mode)
    {
        ArgumentNullException.ThrowIfNull(signerIds);
        var distinct = signerIds.Distinct().ToList();
        if (distinct.Count == 0)
        {
            throw new DomainException(Texts.T("Додайте щонайменше одного підписанта."));
        }

        if (distinct.Count > Document.MaxSigners)
        {
            throw new DomainException(Texts.T("Маршрут не може містити більше {0} підписантів.", Document.MaxSigners));
        }

        SigningMode = mode;
        if (_signers.OrderBy(static s => s.Order).Select(static s => s.UserId).SequenceEqual(distinct))
        {
            return;
        }

        _signers.Clear();
        _signers.AddRange(distinct.Select((userId, index) => new SavedRouteSigner(Id, userId, index + 1)));
    }

    /// <summary>
    /// Sets the signature every signer makes, or leaves it to the file of each document. Only a cumulative format may
    /// be chosen, like for a new document (<see cref="Document.SetSignatureProfile"/>). Whether the file suits it (PAdES
    /// needs a PDF) is decided when a document is made.
    /// </summary>
    /// <param name="format">The format, or <see langword="null"/> to leave the whole signature to the file.</param>
    /// <param name="packaging">The packaging, or <see langword="null"/> for the default one.</param>
    /// <param name="level">The level, or <see langword="null"/> for the format's default.</param>
    public void SetSignature(SignatureFormat? format, SignaturePackaging? packaging, string? level)
    {
        if (format is null && packaging is null && level is null)
        {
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

        SignatureFormat = chosen;
        SignaturePackaging = SignatureChain.PackagingOf(chosen, wrapped);
        SignatureLevel = level;
    }
}
