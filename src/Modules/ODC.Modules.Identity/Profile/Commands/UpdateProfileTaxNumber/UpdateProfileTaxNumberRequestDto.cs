using System.ComponentModel.DataAnnotations;

namespace ODC.Modules.Identity.Profile.Commands.UpdateProfileTaxNumber;

/// <summary>
/// Body of <c>PUT /api/v1/profile/tax-number</c>.
/// </summary>
/// <param name="TaxNumber">The person's own taxpayer number (РНОКПП, ten digits); empty removes it.</param>
public sealed record UpdateProfileTaxNumberRequestDto([Display(Name = "РНОКПП")][MaxLength(32)] string? TaxNumber);
