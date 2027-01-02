using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.Domain;

/// <summary>
/// What names a person in a certificate issued in the EU: the value of the subject's <c>serialNumber</c> attribute
/// (ETSI EN 319 412-1 §5.1.3 — «PNOEE-38001085718», «PASSK-P3000180» —, or whatever the provider wrote there). The author of a
/// document names it instead of a taxpayer number, and the certificate of the signature must carry the same one.
/// </summary>
public static class EuropeanIdentifier
{
    /// <summary>
    /// The shortest identifier.
    /// </summary>
    public const int MinLength = 2;

    /// <summary>
    /// The longest one (the attribute itself holds 64 characters at most).
    /// </summary>
    public const int MaxLength = 64;

    /// <summary>
    /// The code of the refusal of a person named so on a route whose signatures are not made for the EU.
    /// </summary>
    public const string ProfileRequiredCode = "european_profile_required";

    /// <summary>
    /// The code of the refusal while the cabinet takes no such signers.
    /// </summary>
    public const string OffCode = "european_signers_off";

    /// <summary>
    /// The characters of a printable string beside the letters and digits.
    /// </summary>
    private const string Marks = " '()+,-./:=?";

    /// <summary>
    /// Reads what an author typed.
    /// </summary>
    /// <param name="typed">The text, or nothing.</param>
    /// <returns>The identifier without the spaces around it, or <see langword="null"/> for nothing.</returns>
    /// <exception cref="DomainException">It is no value such an attribute may hold.</exception>
    public static string? Read(string? typed)
    {
        if (string.IsNullOrWhiteSpace(typed))
        {
            return null;
        }

        var identifier = typed.Trim();
        return identifier.Length is >= MinLength and <= MaxLength && identifier.All(static c => char.IsAsciiLetterOrDigit(c) || Marks.Contains(c, StringComparison.Ordinal))
            ? identifier
            : throw new DomainException(Texts.T("Ідентифікатор із сертифіката має містити від {0} до {1} символів: латинські літери, цифри, пробіл і знаки ' ( ) + , - . / : = ?", MinLength, MaxLength));
    }

    /// <summary>
    /// Whether a certificate's identifier is the one the author named: the same characters, whatever their case.
    /// </summary>
    /// <param name="carried">What the certificate carries, or <see langword="null"/>.</param>
    /// <param name="named">What the author named.</param>
    /// <returns>Whether it is.</returns>
    public static bool Matches(string? carried, string named)
        => carried is not null && string.Equals(carried.Trim(), named, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The refusal of a route that asks such a person for a signature no program of theirs can add.
    /// </summary>
    /// <returns>The message.</returns>
    public static string ProfileRequiredMessage()
        => Texts.T("Підписант із сертифікатом, виданим у ЄС, підписує у власній програмі. Виберіть для маршруту підпис «Для ЄС»: PAdES або ASiC-E.");
}
