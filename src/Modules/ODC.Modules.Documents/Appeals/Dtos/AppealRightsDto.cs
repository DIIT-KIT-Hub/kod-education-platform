namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// What the user may do with an appeal now.
/// </summary>
/// <param name="CanAssign">Give it to a unit and a person.</param>
/// <param name="ExtendUntil">The last day they may extend its deadline to, or nothing when it cannot be extended.</param>
/// <param name="RedirectBy">The last day it may be sent on to another body, or nothing when that is not theirs to record.</param>
/// <param name="CanAnswer">Choose the document that answers it.</param>
/// <param name="CanClose">Close it.</param>
/// <param name="CanReopen">Take it back to work.</param>
/// <param name="CanLinkFiles">Add received documents.</param>
/// <param name="CanErase">Erase the personal data of the applicant.</param>
public sealed record AppealRightsDto(
    bool CanAssign,
    DateOnly? ExtendUntil,
    DateOnly? RedirectBy,
    bool CanAnswer,
    bool CanClose,
    bool CanReopen,
    bool CanLinkFiles,
    bool CanErase);
