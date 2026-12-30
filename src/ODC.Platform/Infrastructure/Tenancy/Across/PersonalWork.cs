namespace ODC.Platform.Infrastructure.Tenancy.Across;

/// <summary>
/// For whom a worker does a piece of work (<c>OrganizationScopes.RunAsPersonAsync</c>).
/// </summary>
/// <param name="UserId">The person.</param>
/// <param name="Language">Their language.</param>
/// <param name="Stamp">
/// The fingerprint of the security stamp the account must still have (a new password, a reset or ended sessions change it);
/// <see langword="null"/> when the work itself compares it.
/// </param>
/// <param name="SteppedUp">Whether they confirmed this very work with the second factor.</param>
/// <param name="IpAddress">The address they asked for it from, for the audit trail.</param>
/// <param name="UserAgent">The browser they asked for it from, for the audit trail.</param>
public sealed record PersonalWork(Guid UserId, string Language, string? Stamp, bool SteppedUp, string? IpAddress, string? UserAgent);
