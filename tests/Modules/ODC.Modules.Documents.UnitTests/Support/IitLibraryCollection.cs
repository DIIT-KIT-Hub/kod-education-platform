namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The test classes that start the real IIT library (<c>IitSignatureVerifier</c>). The native library keeps its state for
/// the whole process — its settings, its certificate store, the caches beside its modules that every start removes — and
/// the server has one verifier: the classes of this collection run one after another, never beside each other.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class IitLibraryCollection
{
    /// <summary>
    /// The collection's name.
    /// </summary>
    public const string Name = "IIT library";
}
