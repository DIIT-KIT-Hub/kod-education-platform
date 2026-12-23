using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Auditing;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Signing.Domain;

/// <summary>
/// A file signed with the file signing tool (<c>/signing</c>), kept for the person who signed it: the signature file,
/// the signed files when the signature does not hold them (a detached signature) and what the server read from the
/// signature. It lives in the organization the person signed in, counts towards their quota and the organization's,
/// and only its owner sees it. Only a signature the server verified is kept (a signature it cannot verify would make
/// the cabinet a store of arbitrary files). When its owner leaves the organization it is deleted after
/// <see cref="RemoveAfter"/>, unless they get a position there again.
/// </summary>
public sealed class SignedFile : Entity
{
    /// <summary>
    /// The longest title (the names of the signed files).
    /// </summary>
    public const int TitleMaxLength = 500;

    /// <summary>
    /// The longest code of the reason a signature was not verified.
    /// </summary>
    public const int ReasonMaxLength = 64;

    /// <summary>
    /// The most files one signature kept here may cover.
    /// </summary>
    public const int MaxOriginals = 50;

    /// <summary>
    /// The signed files kept beside a detached signature.
    /// </summary>
    private readonly List<SignedFileOriginal> _originals = [];

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFile"/> class.
    /// </summary>
    /// <param name="ownerId">The member who signed.</param>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The packaging.</param>
    /// <param name="level">The signature level, or <see langword="null"/>.</param>
    /// <param name="names">The names of the signed files.</param>
    /// <param name="signature">The signature file.</param>
    /// <param name="originals">The signed files kept beside a detached signature (none for the other packagings).</param>
    /// <param name="verification">What the server read from the signature (it must have verified it).</param>
    /// <param name="createdAt">When it was saved.</param>
    /// <exception cref="DomainException">No file was named or the signature was not verified.</exception>
    public SignedFile(
        Guid ownerId,
        SignatureFormat format,
        SignaturePackaging packaging,
        string? level,
        IReadOnlyList<string> names,
        StoredFile signature,
        IEnumerable<StoredFile> originals,
        SignedFileVerification verification,
        DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(originals);
        ArgumentNullException.ThrowIfNull(verification);
        if (names.Count == 0)
        {
            throw new DomainException(Texts.T("Перелік підписаних файлів некоректний. Підпишіть файли ще раз."));
        }

        if (verification.Check is null || verification.Certificate is null || verification.SignedAt is null)
        {
            throw new DomainException(Texts.T("Кабінет зберігає лише підписи, які перевірив сервер."));
        }

        OwnerId = ownerId;
        Format = format;
        Packaging = packaging;
        Level = string.IsNullOrWhiteSpace(level) ? null : Guard.Text(level, DocumentSignature.LevelMaxLength, "Рівень підпису");
        Title = Shorten(string.Join(", ", names));
        FileCount = names.Count;
        Signature = signature;
        _originals.AddRange(originals.Select(file => new SignedFileOriginal(Id, file)));
        Certificate = verification.Certificate;
        SignedAt = verification.SignedAt;
        Check = verification.Check;
        Unverified = verification.Reason is { } reason ? Guard.Text(reason, ReasonMaxLength, "Причина") : null;
        CreatedAt = createdAt;
        TotalSize = signature.Size + _originals.Sum(static o => o.File.Size);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="SignedFile"/> class for EF Core.
    /// </summary>
    private SignedFile()
    {
        Title = null!;
        Signature = null!;
    }

    /// <summary>
    /// Gets the member who signed.
    /// </summary>
    public Guid OwnerId { get; private set; }

    /// <summary>
    /// Gets the signature format.
    /// </summary>
    public SignatureFormat Format { get; private set; }

    /// <summary>
    /// Gets the packaging.
    /// </summary>
    public SignaturePackaging Packaging { get; private set; }

    /// <summary>
    /// Gets the signature level, or <see langword="null"/>.
    /// </summary>
    public string? Level { get; private set; }

    /// <summary>
    /// Gets the names of the signed files, separated by commas (cut to <see cref="TitleMaxLength"/>).
    /// </summary>
    [AuditMask]
    public string Title { get; private set; }

    /// <summary>
    /// Gets how many files the signature covers.
    /// </summary>
    public int FileCount { get; private set; }

    /// <summary>
    /// Gets the signature file.
    /// </summary>
    [AuditMask]
    public StoredFile Signature { get; private set; }

    /// <summary>
    /// Gets the signed files kept beside a detached signature.
    /// </summary>
    public IReadOnlyList<SignedFileOriginal> Originals => _originals;

    /// <summary>
    /// Gets the signer's certificate as the server read it, or <see langword="null"/> when it did not verify the
    /// signature.
    /// </summary>
    public SignerCertificate? Certificate { get; private set; }

    /// <summary>
    /// Gets the signing time the server read from the signature, or <see langword="null"/>.
    /// </summary>
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>
    /// Gets who verified the signature on the server, or <see langword="null"/> when it was not verified.
    /// </summary>
    public SignatureCheck? Check { get; private set; }

    /// <summary>
    /// Gets the code of the reason the server did not verify the signature (e.g. <c>signature_unverifiable</c>), or
    /// <see langword="null"/>.
    /// </summary>
    public string? Unverified { get; private set; }

    /// <summary>
    /// Gets the bytes it takes in the storage: the signature and the kept files.
    /// </summary>
    public long TotalSize { get; private set; }

    /// <summary>
    /// Gets when it was saved.
    /// </summary>
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// Gets when it is deleted because its owner left the organization, or <see langword="null"/> while they work there.
    /// </summary>
    public DateTimeOffset? RemoveAfter { get; private set; }

    /// <summary>
    /// Schedules the deletion after the owner left the organization; an earlier schedule stands (a second delivery of
    /// the departure does not postpone it).
    /// </summary>
    /// <param name="at">When it is deleted.</param>
    public void ScheduleRemoval(DateTimeOffset at) => RemoveAfter ??= at;

    /// <summary>
    /// Keeps it again: its owner got a position in the organization again.
    /// </summary>
    public void KeepAgain() => RemoveAfter = null;

    /// <summary>
    /// Lists the storage keys of every file it keeps.
    /// </summary>
    /// <returns>The keys.</returns>
    public IEnumerable<string> StorageKeys() => _originals.Select(static o => o.File.StorageKey).Prepend(Signature.StorageKey);

    /// <summary>
    /// Cuts a title to <see cref="TitleMaxLength"/> characters with an ellipsis.
    /// </summary>
    /// <param name="title">The title.</param>
    /// <returns>The title that fits.</returns>
    private static string Shorten(string title) => title.Length <= TitleMaxLength ? title : string.Concat(title.AsSpan(0, TitleMaxLength - 1), "…");
}
