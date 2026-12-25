using System.ComponentModel.DataAnnotations;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Paging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Documents.Reassignment.Queries.PreviewReassignment;

/// <summary>
/// Shows the documents on whose routes a person would be replaced.
/// </summary>
[RequirePermission(Permissions.Documents.Manage)]
public sealed record PreviewReassignmentQuery : PageRequest, IQuery<Result<PagedResult<ReassignableDocumentDto>>>
{
    /// <summary>
    /// Gets who is replaced.
    /// </summary>
    [Display(Name = "Кого замінити")]
    [Required]
    public Guid? FromId { get; init; }

    /// <summary>
    /// Gets who is asked instead.
    /// </summary>
    [Display(Name = "Ким замінити")]
    [Required]
    public Guid? ToId { get; init; }
}
