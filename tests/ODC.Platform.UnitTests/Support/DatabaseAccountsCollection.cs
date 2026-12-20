namespace ODC.Platform.UnitTests.Support;

/// <summary>
/// The test classes that create PostgreSQL accounts and databases of their own on the test server
/// (<c>AdministrationAccountTests</c>, <c>MasterRoleTests</c>). They empty every pool of the process before they begin
/// (their connections beside the slots' pools must fit into the server's <c>max_connections</c>) and one of them checks
/// that a suspension empties only the organization's own pools (review R5-10): the classes of this collection run one
/// after another, so neither clears the pools under the other; the other classes still run beside them.
/// </summary>
[CollectionDefinition(Name)]
public sealed class DatabaseAccountsCollection
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "Database accounts";
}
