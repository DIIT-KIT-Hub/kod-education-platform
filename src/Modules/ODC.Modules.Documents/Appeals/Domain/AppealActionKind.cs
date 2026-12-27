namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// What was done with an appeal: a line of its timeline.
/// </summary>
public enum AppealActionKind
{
    /// <summary>Registered.</summary>
    Registered,

    /// <summary>Given to a unit or a person.</summary>
    Assigned,

    /// <summary>Its deadline extended.</summary>
    Extended,

    /// <summary>Sent on to another body.</summary>
    Redirected,

    /// <summary>An answer chosen: a document that is being signed.</summary>
    AnswerLinked,

    /// <summary>The chosen answer taken off.</summary>
    AnswerUnlinked,

    /// <summary>The answer signed.</summary>
    Answered,

    /// <summary>Closed.</summary>
    Closed,

    /// <summary>Taken back to work.</summary>
    Reopened,

    /// <summary>A received document added.</summary>
    FileLinked,

    /// <summary>A received document taken off.</summary>
    FileUnlinked,

    /// <summary>The personal data of the applicant erased.</summary>
    Erased,

    /// <summary>Marked to be returned to the applicant; its day is the last one for it.</summary>
    ReturnPlanned,

    /// <summary>That mark taken off.</summary>
    ReturnUnplanned,

    /// <summary>Returned to the applicant.</summary>
    Returned,

    /// <summary>Its deadline shortened.</summary>
    Shortened,

    /// <summary>Left without consideration.</summary>
    SetAside,
}
