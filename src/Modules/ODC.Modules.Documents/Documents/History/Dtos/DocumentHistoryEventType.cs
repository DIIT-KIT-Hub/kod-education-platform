namespace ODC.Modules.Documents.Documents.History.Dtos;

/// <summary>
/// What happened to a document, in the order things that share a moment are told.
/// </summary>
public enum DocumentHistoryEventType
{
    /// <summary>It was registered.</summary>
    Created = 0,

    /// <summary>The author changed its details or the kind of its signatures.</summary>
    DetailsChanged = 1,

    /// <summary>The author replaced its file.</summary>
    FileReplaced = 2,

    /// <summary>The author changed its route.</summary>
    RouteChanged = 3,

    /// <summary>Signatures stopped counting (the reason tells why).</summary>
    SignaturesAnnulled = 4,

    /// <summary>It was sent to the people of its route.</summary>
    Sent = 5,

    /// <summary>A person signed it.</summary>
    Signed = 6,

    /// <summary>A person refused it.</summary>
    Refused = 7,

    /// <summary>The author withdrew it.</summary>
    Withdrawn = 8,

    /// <summary>Everyone on its route did what it asked of them: it is signed or approved.</summary>
    Completed = 9,

    /// <summary>It was moved to the archive.</summary>
    Archived = 10,

    /// <summary>It was taken back from the archive.</summary>
    Restored = 11,

    /// <summary>A participant approved it.</summary>
    Approved = 12,

    /// <summary>A participant confirmed that they have read it.</summary>
    Acknowledged = 13,

    /// <summary>The deadline of the current stage was moved (the reason and the new deadline tell how).</summary>
    DeadlineMoved = 14,

    /// <summary>A person was put in place of another one on its route.</summary>
    Reassigned = 15,

    /// <summary>It was signed outside the cabinet and brought in.</summary>
    Imported = 16,

    /// <summary>A resolution was written on it.</summary>
    ResolutionCreated = 17,

    /// <summary>A part of a resolution on it was handed on.</summary>
    ResolutionDelegated = 18,

    /// <summary>A report about a resolution on it was given.</summary>
    ResolutionReported = 19,

    /// <summary>A report about a resolution on it was accepted.</summary>
    ResolutionAccepted = 20,

    /// <summary>A report about a resolution on it was returned.</summary>
    ResolutionReturned = 21,

    /// <summary>A resolution on it was called off.</summary>
    ResolutionCancelled = 22,

    /// <summary>The last day of a resolution on it was moved.</summary>
    ResolutionDueMoved = 23,

    /// <summary>A resolution on it was taken under control or off it.</summary>
    ResolutionControlChanged = 24,

    /// <summary>The people of a resolution on it were changed.</summary>
    ResolutionAssigneesChanged = 25,

    /// <summary>A journal took it: it got its registration index.</summary>
    Registered = 26,

    /// <summary>A person put the seal of the organization on it.</summary>
    Sealed = 27,

    /// <summary>The terms of the contract were changed after it was completed.</summary>
    ContractTermsChanged = 28,

    /// <summary>The contract was terminated or carried out.</summary>
    ContractClosed = 29,

    /// <summary>A stage of its route was skipped as it was sent: the document did not meet its conditions (the count is the number of the
    /// stage, the note tells why).</summary>
    StageSkipped = 40,

    /// <summary>A resolution on it was signed by its author.</summary>
    ResolutionSigned = 50,

    /// <summary>Its parties were asked to annul it: they have the act.</summary>
    AnnulmentStarted = 60,

    /// <summary>A party refused to annul it, or the act was withdrawn: it stays in force.</summary>
    AnnulmentDeclined = 61,

    /// <summary>Its parties agreed: it is annulled.</summary>
    Annulled = 62,
}
