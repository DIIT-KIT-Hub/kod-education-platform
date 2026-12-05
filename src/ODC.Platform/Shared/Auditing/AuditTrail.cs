namespace ODC.Platform.Shared.Auditing;

/// <summary>
/// The trail an audit entry belongs in, for a request that saves both databases.
/// </summary>
public enum AuditTrail
{
    /// <summary>
    /// The database that saves next: an organization's change in its database, an account or catalog change in the
    /// master one (the request saves only one of them).
    /// </summary>
    Either,

    /// <summary>
    /// The organization of the request, whatever saves first (the account is saved in the master database before the
    /// positions are, yet the change is the organization's: its administrators read its trail).
    /// </summary>
    Organization,

    /// <summary>
    /// The platform's trail in the master database (creating, suspending or deleting an organization).
    /// </summary>
    Platform,
}
