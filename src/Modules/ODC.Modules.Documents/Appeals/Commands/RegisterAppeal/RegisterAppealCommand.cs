using ODC.Modules.Documents.Appeals.Dtos;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Documents.Appeals.Commands.RegisterAppeal;

/// <summary>
/// Registers an appeal in the journal of its kind and works its deadline out.
/// </summary>
/// <param name="Appeal">What the registrar wrote down.</param>
[RequirePermission(Permissions.Appeals.Manage)]
public sealed record RegisterAppealCommand(AppealRegistrationRequestDto Appeal) : ICommand<Result<Guid>>;
