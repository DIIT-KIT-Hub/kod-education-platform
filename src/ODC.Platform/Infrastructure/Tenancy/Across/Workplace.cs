using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// An organization a person may open, and why.
/// </summary>
/// <param name="Organization">The organization.</param>
/// <param name="Access">Why the person may act there (member, guest, platform administrator).</param>
public sealed record Workplace(Organization Organization, OrganizationAccess Access);
