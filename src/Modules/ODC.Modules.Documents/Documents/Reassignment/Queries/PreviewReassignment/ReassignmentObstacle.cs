namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// Why a person cannot take somebody's place on a document.
/// </summary>
public enum ReassignmentObstacle
{
    /// <summary>They are on its route already.</summary>
    OnRoute = 1,

    /// <summary>They lack the permission the role needs.</summary>
    NoPermission = 2,

    /// <summary>Somebody is signing the document at this moment.</summary>
    BeingSigned = 3,
}
