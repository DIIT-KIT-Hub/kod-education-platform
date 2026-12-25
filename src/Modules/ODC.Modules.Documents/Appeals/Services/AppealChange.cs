using ODC.Modules.Documents.Appeals.Domain;

namespace ODC.Modules.Documents.Appeals.Services;

/// <summary>
/// An appeal somebody changes.
/// </summary>
/// <param name="Appeal">The appeal, tracked.</param>
/// <param name="UserId">Who changes it.</param>
/// <param name="Moment">When.</param>
internal sealed record AppealChange(Appeal Appeal, Guid UserId, DateTimeOffset Moment);
