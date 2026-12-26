using System.ComponentModel.DataAnnotations;
using ODC.Modules.Documents.Documents.Domain;

namespace ODC.Modules.Documents.Documents.Packages.Dtos;

/// <summary>
/// The revision of an annex the author was shown: a form names its fields <c>AnnexRevisions[0].Id</c>,
/// <c>AnnexRevisions[0].Revision</c>.
/// </summary>
public sealed class AnnexRevisionInputDto
{
    /// <summary>
    /// Gets or sets the annex.
    /// </summary>
    [Display(Name = "Додаток")]
    [Required]
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets its revision.
    /// </summary>
    [Display(Name = "Версія додатка")]
    [Required]
    public int? Revision { get; set; }

    /// <summary>
    /// Reads the revisions of a request (their annotations have been checked).
    /// </summary>
    /// <param name="revisions">The revisions as they were sent.</param>
    /// <returns>The revisions.</returns>
    public static IReadOnlyList<AnnexRevision> Read(IEnumerable<AnnexRevisionInputDto>? revisions)
        => [.. (revisions ?? []).OfType<AnnexRevisionInputDto>().Select(static r => new AnnexRevision(r.Id, r.Revision!.Value))];
}
