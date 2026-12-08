namespace ODC.Platform.Shared.Domain.Tenancy;

/// <summary>
/// How far the creation of an organization has come (review I7.7): the request only registers it, and the creation
/// runs in the background, recording each step, so the administrator's page shows the progress and a start or another
/// server finishes an interrupted one.
/// </summary>
public enum OrganizationCreationStep
{
    /// <summary>
    /// Registered, waiting for the background work.
    /// </summary>
    Queued,

    /// <summary>
    /// Creating the database and its roles.
    /// </summary>
    Database,

    /// <summary>
    /// Running the migrations of the database.
    /// </summary>
    Schema,

    /// <summary>
    /// Writing the root unit of the structure.
    /// </summary>
    Structure,
}
