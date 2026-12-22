namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// How the signatures of one document come together. In the cumulative formats every signer adds a signature to the file
/// signed before them, so the newest signature file holds all signatures of the document: one CAdES container (.p7s)
/// with several signers, one PDF with incremental signatures (PAdES), one ASiC-E container. The signing library appends
/// nothing to XAdES and to ASiC-S: their signatures are independent, each over the same document file.
/// </summary>
public static class SignatureChain
{
    /// <summary>
    /// The level of a XAdES, PAdES or ASiC-E route whose author chose none: with the data for long-term validation (a
    /// baseline level; CAdES and ASiC-S get <see cref="CadesLongTermCa"/>: <see cref="DefaultLevelOf"/>).
    /// </summary>
    public const string DefaultLevel = "B-LT";

    /// <summary>
    /// The CAdES level with the full data of the CA for verification (the default of CAdES).
    /// </summary>
    public const string CadesLongTermCa = "XL-CSK";

    /// <summary>
    /// The packaging of a route whose author chose none: the signature file holds the data (CAdES only; the other
    /// formats always envelop it).
    /// </summary>
    public const SignaturePackaging DefaultPackaging = SignaturePackaging.Enveloped;

    /// <summary>
    /// How long a signer holds the turn to add the next signature; the others wait (see <see cref="Document.BeginSigning"/>).
    /// </summary>
    public static readonly TimeSpan TurnDuration = TimeSpan.FromMinutes(10);

    /// <summary>
    /// The longest a signer holds one turn by renewing it: while it lasts the author can neither withdraw the document
    /// nor replace its file.
    /// </summary>
    public static readonly TimeSpan LongestTurn = TimeSpan.FromMinutes(30);

    /// <summary>
    /// The levels of a CAdES signature, the highest first: CAdES-X Long with the full data of the CA
    /// for verification, CAdES-X Long, CAdES-C, CAdES-T and CAdES-BES.
    /// </summary>
    public static readonly IReadOnlyList<string> CadesLevels = [CadesLongTermCa, "XL", "C", "T", "BES"];

    /// <summary>
    /// The levels of a XAdES or PAdES signature (the ETSI baseline profiles), the highest first: B-LTA, B-LT, B-T, B-B.
    /// </summary>
    public static readonly IReadOnlyList<string> BaselineLevels = ["B-LTA", DefaultLevel, "B-T", "B-B"];

    /// <summary>
    /// The format of a route whose author chose none: PAdES keeps a PDF a PDF, any other file gets CAdES.
    /// </summary>
    /// <param name="pdf">Whether the document is a PDF.</param>
    /// <returns>The format.</returns>
    public static SignatureFormat DefaultFormat(bool pdf) => pdf ? SignatureFormat.PAdES : SignatureFormat.CAdES;

    /// <summary>
    /// The levels a signature of the format may have: CAdES its own, XAdES and PAdES the baseline ones, an ASiC
    /// container either — the level then also says which signature the container holds (<see cref="InsideOf"/>).
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <returns>The levels, the highest first.</returns>
    public static IReadOnlyList<string> LevelsOf(SignatureFormat format) => format switch
    {
        SignatureFormat.CAdES => CadesLevels,
        SignatureFormat.XAdES or SignatureFormat.PAdES => BaselineLevels,
        _ => [.. CadesLevels, .. BaselineLevels],
    };

    /// <summary>
    /// Whether a level fits the format.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <param name="level">The level.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsLevelOf(SignatureFormat format, string? level) => level is not null && LevelsOf(format).Contains(level, StringComparer.Ordinal);

    /// <summary>
    /// Whether a signature of one level holds everything another level asks for: a level of the same kind (CAdES or
    /// baseline) that is the same or higher.
    /// </summary>
    /// <param name="level">The level of the signature.</param>
    /// <param name="required">The level asked for.</param>
    /// <returns>Whether it does.</returns>
    public static bool IsAtLeast(string? level, string required)
    {
        ArgumentNullException.ThrowIfNull(required);
        return level is not null && (Reaches(CadesLevels, level, required) || Reaches(BaselineLevels, level, required));
    }

    /// <summary>
    /// The level of a format whose author chose none: CAdES-X Long with the full data of the CA for
    /// CAdES and ASiC-S (CAdES inside), B-LT for XAdES, PAdES and ASiC-E (XAdES inside).
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <returns>The level.</returns>
    public static string DefaultLevelOf(SignatureFormat format)
        => format is SignatureFormat.CAdES or SignatureFormat.AsicS ? CadesLongTermCa : DefaultLevel;

    /// <summary>
    /// The signature an ASiC container holds at a level: a CAdES level means CAdES signatures, a baseline one XAdES.
    /// </summary>
    /// <param name="level">The level.</param>
    /// <returns><see cref="SignatureFormat.CAdES"/> or <see cref="SignatureFormat.XAdES"/>.</returns>
    public static SignatureFormat InsideOf(string level)
        => CadesLevels.Contains(level, StringComparer.Ordinal) ? SignatureFormat.CAdES : SignatureFormat.XAdES;

    /// <summary>
    /// Whether signatures made with one profile can be continued with another: the same format and packaging, and for
    /// an ASiC container the same kind of signature inside (the signing library appends only its own kind). Another
    /// level of the same kind keeps them.
    /// </summary>
    /// <param name="format">The format of the signatures.</param>
    /// <param name="packaging">Their packaging.</param>
    /// <param name="level">Their level.</param>
    /// <param name="nextFormat">The format of the next one.</param>
    /// <param name="nextPackaging">Its packaging.</param>
    /// <param name="nextLevel">Its level.</param>
    /// <returns>Whether it continues them.</returns>
    public static bool Continues(SignatureFormat format, SignaturePackaging packaging, string? level, SignatureFormat nextFormat, SignaturePackaging nextPackaging, string nextLevel)
        => format == nextFormat
            && packaging == nextPackaging
            && (format is not (SignatureFormat.AsicS or SignatureFormat.AsicE) || level is null || InsideOf(level) == InsideOf(nextLevel));

    /// <summary>
    /// Determines whether signatures of the format are added to one container.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <returns><see langword="true"/> for CAdES, PAdES and ASiC-E (the signing library appends nothing to XAdES and
    /// ASiC-S).</returns>
    public static bool IsCumulative(SignatureFormat format) => format is not (SignatureFormat.XAdES or SignatureFormat.AsicS);

    /// <summary>
    /// The packaging a format signs with: only CAdES and XAdES have a choice, the others always envelop the data.
    /// </summary>
    /// <param name="format">The signature format.</param>
    /// <param name="packaging">The chosen packaging.</param>
    /// <returns>The packaging to sign with.</returns>
    public static SignaturePackaging PackagingOf(SignatureFormat format, SignaturePackaging packaging)
        => format is SignatureFormat.CAdES or SignatureFormat.XAdES ? packaging : SignaturePackaging.Enveloped;

    /// <summary>
    /// Whether both levels are of one kind and the first is the same as the second or higher.
    /// </summary>
    /// <param name="levels">The levels of the kind, the highest first.</param>
    /// <param name="level">The level of the signature.</param>
    /// <param name="required">The level asked for.</param>
    /// <returns>Whether it is.</returns>
    private static bool Reaches(IReadOnlyList<string> levels, string level, string required)
    {
        var kind = levels.ToList();
        var own = kind.IndexOf(level);
        return own >= 0 && own <= kind.IndexOf(required);
    }
}
