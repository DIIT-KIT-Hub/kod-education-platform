using ODC.Modules.Documents.Documents.Commands.UpdateDocument;

namespace ODC.Modules.Documents.UnitTests.Support;

/// <summary>
/// The command an author saves a document of organization A with.
/// </summary>
internal static class DocumentChange
{
    /// <summary>
    /// Builds a change that keeps the draft with signer A on its route; a test sets the rest with <c>with</c>.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="world">The cabinet.</param>
    /// <param name="type">The type.</param>
    /// <returns>The command.</returns>
    public static UpdateDocumentCommand Of(Guid id, DocumentWorld world, Guid type)
        => new(id, "Змінений документ", null, type, world.World.AHr.Id, RouteOf.Sequence(world.SignerA.Id), DocumentTestBase.Cades, false, null);
}
