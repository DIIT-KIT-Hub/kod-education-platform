using ODC.Modules.Documents.Documents.Domain;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Documents.PrintedForms.Services;

/// <summary>
/// The names of what a signature is, as the pages of the cabinet say them.
/// </summary>
internal static class SignatureNames
{
    /// <summary>
    /// The name of a signature: the level's name, which names the kind (an ASiC container adds its own name before it); a level
    /// shown as it is follows the format's name; without a level, the format alone.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <param name="level">The level found in it.</param>
    /// <returns>The name, e.g. «CAdES-T», «PAdES-B-LT», «ASiC-E XAdES-B-LT».</returns>
    public static string Of(SignatureFormat format, string? level)
    {
        var title = TitleOf(format);
        if (string.IsNullOrEmpty(level))
        {
            return title;
        }

        var name = LevelOf(format, level);
        return name is null || IsContainer(format) ? $"{title} {name ?? level}" : name;
    }

    /// <summary>
    /// Where the data stands.
    /// </summary>
    /// <param name="packaging">The packaging.</param>
    /// <returns>The name.</returns>
    public static string Of(SignaturePackaging packaging)
        => packaging == SignaturePackaging.Detached ? Texts.T("окремо від даних (зовнішній)") : Texts.T("з даними (внутрішній)");

    /// <summary>
    /// Who verified a signature when the cabinet received it.
    /// </summary>
    /// <param name="check">The check.</param>
    /// <returns>The name.</returns>
    public static string Of(SignatureCheck check)
        => check == SignatureCheck.Server
            ? Texts.T("Перевірено сервером: підпис, документ і кваліфікований сертифікат")
            : Texts.T("Не перевірено сервером: прийнято без криптографічної перевірки");

    /// <summary>
    /// Why a signature no longer counts.
    /// </summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The name.</returns>
    public static string Of(AnnulmentReason reason) => reason switch
    {
        AnnulmentReason.FileReplaced => Texts.T("файл документа замінено"),
        AnnulmentReason.RouteChanged => Texts.T("підписанта прибрано з маршруту"),
        _ => Texts.T("автор обрав інший формат підпису"),
    };

    /// <summary>
    /// What a route asked of a participant.
    /// </summary>
    /// <param name="role">The role.</param>
    /// <returns>The name.</returns>
    public static string Of(ParticipantRole role) => role switch
    {
        ParticipantRole.Sign => Texts.In("participant-role", "Підписує"),
        ParticipantRole.Approve => Texts.In("participant-role", "Погоджує"),
        ParticipantRole.Acknowledge => Texts.In("participant-role", "Ознайомлюється"),
        ParticipantRole.Seal => Texts.In("participant-role", "Накладає печатку організації"),
        _ => Texts.In("participant-role", "Отримує копію"),
    };

    /// <summary>
    /// The name of a format.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns>The name.</returns>
    private static string TitleOf(SignatureFormat format) => format switch
    {
        SignatureFormat.AsicE => "ASiC-E",
        SignatureFormat.AsicS => "ASiC-S",
        _ => format.ToString(),
    };

    /// <summary>
    /// The name of a level.
    /// </summary>
    /// <param name="format">The format of the signature.</param>
    /// <param name="level">The level.</param>
    /// <returns>The name, or <see langword="null"/> for a level that does not fit the format (an earlier version kept it).</returns>
    private static string? LevelOf(SignatureFormat format, string level)
    {
        var isContainer = IsContainer(format);
        var isCades = format == SignatureFormat.CAdES || isContainer;
        return level switch
        {
            SignatureChain.CadesLongTermCa when isCades => Texts.T("CAdES-X Long (повні дані надавача)"),
            SignatureChain.CadesLongTerm when isCades => "CAdES-X Long",
            SignatureChain.CadesReferences or SignatureChain.CadesTimeStamp or SignatureChain.CadesBasic when isCades => $"CAdES-{level}",
            SignatureChain.CadesArchive when format == SignatureFormat.CAdES => Texts.T("CAdES з архівною позначкою часу"),
            SignatureChain.BaselineArchive or SignatureChain.BaselineLongTerm or SignatureChain.BaselineTimeStamp or SignatureChain.BaselineBasic when format == SignatureFormat.PAdES => $"PAdES-{level}",
            SignatureChain.BaselineArchive or SignatureChain.BaselineLongTerm or SignatureChain.BaselineTimeStamp or SignatureChain.BaselineBasic when format == SignatureFormat.XAdES || isContainer => $"XAdES-{level}",
            _ => null,
        };
    }

    /// <summary>
    /// Whether a format is a container, whose level names the kind of signature inside.
    /// </summary>
    /// <param name="format">The format.</param>
    /// <returns><see langword="true"/> for ASiC.</returns>
    private static bool IsContainer(SignatureFormat format) => format is SignatureFormat.AsicE or SignatureFormat.AsicS;
}
