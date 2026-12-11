using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;
using ODC.SharedKernel.Security;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;

/// <summary>
/// Enters or changes the person's own taxpayer number (РНОКПП): only whoever may change every account as a whole, a
/// platform administrator; everyone else asks an administrator, who enters it in the employee's card.
/// </summary>
/// <param name="TaxNumber">The number; empty removes it.</param>
[NoPermission("The person's own account: the handler changes only theirs, and only for a platform administrator.")]
public sealed record UpdateProfileTaxNumberCommand(string? TaxNumber) : ICommand<Result>;
