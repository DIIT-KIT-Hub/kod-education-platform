namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// The tests of a cabinet split in two processes: a database of their own and two hosts, never beside the tests of the
/// shared application (<see cref="IntegrationCollection"/>), which would double the hosts and connections of a run.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SplitCabinetCollection : ICollectionFixture<SplitCabinet>
{
    /// <summary>
    /// The name of the collection.
    /// </summary>
    public const string Name = "Split cabinet";
}
