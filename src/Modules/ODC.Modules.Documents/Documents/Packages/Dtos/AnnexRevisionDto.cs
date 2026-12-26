using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Packages.Dtos;

/// <summary>
/// The revision of an annex, which the sending of its document names.
/// </summary>
/// <param name="Id">The annex.</param>
/// <param name="Revision">Its revision.</param>
public sealed record AnnexRevisionDto(Guid Id, int Revision)
{
    /// <summary>
    /// The revisions of the annexes of a package, in their order.
    /// </summary>
    /// <param name="package">The package, or <see langword="null"/> for a document without annexes.</param>
    /// <returns>The revisions.</returns>
    public static IReadOnlyList<AnnexRevisionDto> Of(DocumentPackage? package) => package is null ? [] : [.. package.Annexes.Select(static a => new AnnexRevisionDto(a.Id, a.Revision))];
}
