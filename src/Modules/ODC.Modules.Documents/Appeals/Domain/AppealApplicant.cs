namespace ODC.Modules.Documents.Appeals.Domain;

/// <summary>
/// Who turned to the organization, as the registrar wrote it down.
/// </summary>
/// <param name="Name">The full name.</param>
/// <param name="Address">Where they live or want the answer.</param>
/// <param name="Phone">The phone number.</param>
/// <param name="Email">The e-mail address.</param>
/// <param name="SocialCategory">The social category they named.</param>
public sealed record AppealApplicant(string? Name, string? Address = null, string? Phone = null, string? Email = null, string? SocialCategory = null);
