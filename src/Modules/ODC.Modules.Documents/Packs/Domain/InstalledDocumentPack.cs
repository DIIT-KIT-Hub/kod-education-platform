using ODC.SharedKernel.Domain;

namespace ODC.Modules.Documents.Packs.Domain;

/// <summary>
/// One installation of a pack: when, by whom and what it created. Installing again adds another row, and nothing is ever
/// taken back by it.
/// </summary>
public sealed class InstalledDocumentPack : Entity
{
    /// <summary>
    /// Maximum length of <see cref="PackId"/>.
    /// </summary>
    public const int PackIdMaxLength = 32;

    /// <summary>
    /// Initializes a new instance of the <see cref="InstalledDocumentPack"/> class.
    /// </summary>
    /// <param name="pack">The pack.</param>
    /// <param name="types">The types it created.</param>
    /// <param name="routeId">The base route it created, if any.</param>
    /// <param name="userId">Who installed it.</param>
    /// <param name="moment">The current moment.</param>
    public InstalledDocumentPack(DocumentPack pack, IReadOnlyList<InstalledPackType> types, Guid? routeId, Guid userId, DateTimeOffset moment)
    {
        ArgumentNullException.ThrowIfNull(pack);
        PackId = pack.Id;
        PackVersion = pack.Version;
        Types = types ?? throw new ArgumentNullException(nameof(types));
        RouteId = routeId;
        InstalledById = userId;
        InstalledAt = moment;
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="InstalledDocumentPack"/> class for EF Core materialization.
    /// </summary>
    private InstalledDocumentPack()
    {
        PackId = string.Empty;
        Types = [];
    }

    /// <summary>
    /// Gets the pack.
    /// </summary>
    public string PackId { get; private set; }

    /// <summary>
    /// Gets the version that was installed.
    /// </summary>
    public int PackVersion { get; private set; }

    /// <summary>
    /// Gets the types it created.
    /// </summary>
    public IReadOnlyList<InstalledPackType> Types { get; private set; }

    /// <summary>
    /// Gets the base route it created.
    /// </summary>
    public Guid? RouteId { get; private set; }

    /// <summary>
    /// Gets who installed it.
    /// </summary>
    public Guid InstalledById { get; private set; }

    /// <summary>
    /// Gets when it was installed.
    /// </summary>
    public DateTimeOffset InstalledAt { get; private set; }
}
