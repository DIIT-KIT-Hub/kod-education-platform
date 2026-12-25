namespace ODC.Modules.Documents.Appeals.Dtos;

/// <summary>
/// Who turned to the organization.
/// </summary>
/// <param name="Name">The full name.</param>
/// <param name="Address">The address.</param>
/// <param name="Phone">The phone number.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="SocialCategory">The social category they named.</param>
public sealed record AppealApplicantDto(string Name, string? Address, string? Phone, string? Email, string? SocialCategory);
