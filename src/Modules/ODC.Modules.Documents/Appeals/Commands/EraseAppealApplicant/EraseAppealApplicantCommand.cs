using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.EraseAppealApplicant;

/// <summary>
/// Erases the personal data of the applicant of a finished appeal before its time; it cannot be undone.
/// </summary>
/// <param name="Id">The appeal.</param>
/// <param name="Revision">The revision that was shown.</param>
[RequirePermission(Permissions.Appeals.Manage)]
[RequiresStepUp]
public sealed record EraseAppealApplicantCommand(Guid Id, int Revision) : ICommand<Result>;
