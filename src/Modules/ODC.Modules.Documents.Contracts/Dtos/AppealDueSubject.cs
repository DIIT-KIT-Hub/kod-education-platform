namespace ODC.Modules.Documents.Contracts.Dtos;

/// <summary>
/// Which deadline of a citizen's appeal a reminder is about.
/// </summary>
public enum AppealDueSubject
{
    /// <summary>The answer.</summary>
    Answer,

    /// <summary>The return of the appeal to the applicant, once it is to be returned.</summary>
    Return,

    /// <summary>The first look: the last day an appeal nobody was given yet is sent on, or returned for want of data, in time.</summary>
    FirstReview,

    /// <summary>The written notice that a request for information takes longer.</summary>
    ExtensionNotice,
}
