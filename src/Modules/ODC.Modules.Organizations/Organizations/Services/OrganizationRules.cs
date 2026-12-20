using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Organizations.Organizations.Services;

/// <summary>
/// The routes and texts shared by the slices of the registry of organizations (platform administrators only).
/// </summary>
internal static class OrganizationRules
{
    /// <summary>
    /// Describes an organization in the audit trail.
    /// </summary>
    /// <param name="organization">The organization.</param>
    /// <returns>The description.</returns>
    public static string Describe(Organization organization) => $"«{organization.Name}» ({organization.Code}, база {organization.DatabaseName})";
}
