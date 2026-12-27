namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// What the user may do with an appeal now.
/// </summary>
/// <param name="CanAssign">Give it to a unit and a person.</param>
/// <param name="ExtendUntil">The last day they may extend its deadline to, or nothing when it cannot be extended.</param>
/// <param name="ExtensionNoticeBy">The last day the person who asked for information was to be told of the extension: after it only a notice given in time is
/// written down. Nothing for an appeal and when it cannot be extended.</param>
/// <param name="ShortenUntil">The last day they may shorten its deadline to, or nothing when it cannot be shortened.</param>
/// <param name="ReturnImproperBy">The last day to return an improperly drawn up one in time, or nothing when a return is not theirs to record.</param>
/// <param name="ReturnIncompleteBy">The last day to return one that lacks data in time, or nothing when a return is not theirs to record.</param>
/// <param name="CanSetAside">Leave it without consideration.</param>
/// <param name="RedirectBy">The last day to send it on to another body in time, or nothing when that is not theirs to record; a later day is
/// recorded as a late one.</param>
/// <param name="CanAnswer">Choose the document that answers it.</param>
/// <param name="CanClose">Close it.</param>
/// <param name="CanReopen">Take it back to work.</param>
/// <param name="CanLinkFiles">Add received documents.</param>
/// <param name="CanErase">Erase the personal data of the applicant.</param>
public sealed record AppealRightsDto(
    bool CanAssign,
    DateOnly? ExtendUntil,
    DateOnly? ExtensionNoticeBy,
    DateOnly? ShortenUntil,
    DateOnly? ReturnImproperBy,
    DateOnly? ReturnIncompleteBy,
    bool CanSetAside,
    DateOnly? RedirectBy,
    bool CanAnswer,
    bool CanClose,
    bool CanReopen,
    bool CanLinkFiles,
    bool CanErase);
