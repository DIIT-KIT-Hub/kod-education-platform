using ODC.Modules.Documents.Resolutions.Domain;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Resolutions.Commands.ChangeAssignees;

/// <summary>
/// Changes who carries a resolution out: who wrote it or one above it, or whoever manages the document.
/// </summary>
/// <param name="Id">The resolution.</param>
/// <param name="People">The people from now on.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Documents.View)]
public sealed record ChangeAssigneesCommand(Guid Id, IReadOnlyList<ResolutionPerson> People, int Revision) : ICommand<Result>;
