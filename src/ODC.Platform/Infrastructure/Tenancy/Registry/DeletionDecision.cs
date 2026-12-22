namespace ODC.Platform.Infrastructure.Tenancy.Registry;

/// <summary>
/// The decision of a platform administrator to delete an organization, as its registry row keeps it sealed
/// (<see cref="OrganizationSecrets.SealDeletion"/>, audit DB-01).
/// </summary>
/// <param name="Organization">The organization.</param>
/// <param name="Database">The name of the database it was decided for.</param>
/// <param name="DecidedAt">When it was decided.</param>
/// <param name="Due">When it is carried out.</param>
public sealed record DeletionDecision(Guid Organization, string Database, DateTimeOffset DecidedAt, DateTimeOffset Due)
{
    /// <summary>
    /// Whether it was decided to delete the organization at once (audited then; a later deletion
    /// is audited when it is carried out).
    /// </summary>
    /// <returns>The result.</returns>
    public bool AtOnce() => Due <= DecidedAt;
}
