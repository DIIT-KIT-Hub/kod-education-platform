namespace ODC.Modules.Organizations.Organizations.Queries.GetOrganization;

/// <summary>
/// An entry of an organization's audit trail.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="OccurredAt">When it happened.</param>
/// <param name="Action">The action code.</param>
/// <param name="UserName">Who did it.</param>
/// <param name="UserPhotoId">Their profile photo.</param>
/// <param name="Details">The description.</param>
public sealed record OrganizationEventDto(Guid Id, DateTimeOffset OccurredAt, string Action, string? UserName, Guid? UserPhotoId, string? Details);
