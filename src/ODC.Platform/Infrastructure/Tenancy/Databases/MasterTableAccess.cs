namespace ODC.Platform.Infrastructure.Tenancy.Databases;

/// <summary>
/// What the master database's application role may do with a table of the master
/// (<see cref="OrganizationDatabaseAdmin.MasterAccessOf"/>; reviews R5-Q05, R2-X01, R2-X02).
/// </summary>
public enum MasterTableAccess
{
    /// <summary>
    /// Nothing: a table the master's model does not hold (the log, anything an operator created) is the owner's alone.
    /// </summary>
    None,

    /// <summary>
    /// Only reads: the migrations' history.
    /// </summary>
    Read,

    /// <summary>
    /// Reads and adds rows, never changes or removes one: the platform's audit trail, the Data Protection key ring, the
    /// platform's secrets, the evidence of the bound taxpayer numbers and the operator's approvals of trust lists (review
    /// R2-Y05).
    /// </summary>
    ReadAndAdd,

    /// <summary>
    /// Reads and adds rows and changes only the columns that decide nothing irreversible: the registry of organizations
    /// (audit DB-01). The names of the databases, the passwords of their roles, the keys of the files and the decision to
    /// delete one are written, and a row removed, only by the master's owner (<see cref="MasterDatabase.SaveAsOwnerAsync"/>).
    /// </summary>
    Registry,

    /// <summary>
    /// Reads and writes the rows (the data of the requests).
    /// </summary>
    ReadAndWrite,
}
