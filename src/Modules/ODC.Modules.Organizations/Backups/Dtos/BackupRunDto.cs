using ODC.Platform.Shared.Domain.Tenancy;

namespace ODC.Modules.Organizations.Backups.Dtos;

/// <summary>
/// One backup of the platform or of an organization.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="OrganizationId">The organization, or <see langword="null"/> for the platform.</param>
/// <param name="Code">The organization's code at that time, or <c>platform</c>.</param>
/// <param name="Trigger">Who began it.</param>
/// <param name="RequestedBy">The name of the administrator who asked for it.</param>
/// <param name="StartedAt">When it began (a queued one: when it was asked for).</param>
/// <param name="FinishedAt">When it ended.</param>
/// <param name="Outcome">How far it got.</param>
/// <param name="Folder">The name of its folder.</param>
/// <param name="SizeBytes">Its size.</param>
/// <param name="VerifiedAt">When it was read back whole.</param>
/// <param name="Problem">Why it failed, or what is wrong with it.</param>
public sealed record BackupRunDto(
    Guid Id,
    Guid? OrganizationId,
    string Code,
    BackupTrigger Trigger,
    string? RequestedBy,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    BackupOutcome Outcome,
    string? Folder,
    long? SizeBytes,
    DateTimeOffset? VerifiedAt,
    string? Problem);
