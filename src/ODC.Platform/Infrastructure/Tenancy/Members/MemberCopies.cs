using Microsoft.EntityFrameworkCore;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Persistence.Interceptors;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Registry;
using ODC.Platform.Shared.Domain.Users;

namespace ODC.Platform.Infrastructure.Tenancy.Members;

/// <summary>
/// Writes the profiles of accounts to the databases of the organizations they work in (their memberships) and take part
/// in as guests (their participations: a signer, a chat member from another organization), one organization at a time.
/// An organization that is behind or fails never fails the change of the account: its copies go to
/// <see cref="MemberRepairs"/> and are written again in the background.
/// </summary>
/// <param name="scopes">Creates scopes of the master database.</param>
/// <param name="registry">The registry of organizations.</param>
/// <param name="organizations">Runs work in an organization.</param>
/// <param name="schema">Tells which organizations are ready.</param>
/// <param name="repairs">The copies waiting to be written.</param>
/// <param name="logger">The logger.</param>
public sealed partial class MemberCopies(
    IServiceScopeFactory scopes,
    OrganizationRegistry registry,
    OrganizationScopes organizations,
    OrganizationSchema schema,
    MemberRepairs repairs,
    ILogger<MemberCopies> logger)
{
    /// <summary>
    /// Writes profiles to the organizations of their accounts.
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task CopyAsync(IReadOnlyCollection<MemberProfile> profiles, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        if (profiles.Count == 0)
        {
            return;
        }

        var ids = profiles.Select(static p => p.Id).Distinct().ToList();
        foreach (var group in (await GetOrganizationsOfAsync(ids, cancellationToken)).GroupBy(static m => m.OrganizationId))
        {
            var people = group.Select(static m => m.UserId).ToHashSet();
            await CopyToAsync(group.Key, [.. profiles.Where(p => people.Contains(p.Id))], cancellationToken);
        }
    }

    /// <summary>
    /// Queues profiles to be written to every organization of their accounts in the background (a change of only the
    /// last sign-in).
    /// </summary>
    /// <param name="profiles">The profiles.</param>
    public void Later(IReadOnlyCollection<MemberProfile> profiles)
    {
        ArgumentNullException.ThrowIfNull(profiles);
        repairs.Add(MemberRepairs.Everywhere, profiles.Select(static p => p.Id));
    }

    /// <summary>
    /// Writes the copies that are due, with the accounts' current profiles.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    public async Task RepairAsync(CancellationToken cancellationToken)
    {
        foreach (var (organizationId, userIds) in repairs.Take())
        {
            List<MemberProfile> profiles;
            await using (var scope = scopes.CreateAsyncScope())
            {
                var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
                profiles = [.. (await master.Users.AsNoTracking().Where(u => userIds.Contains(u.Id)).ToListAsync(cancellationToken)).Select(MemberProfile.Of)];
            }

            if (organizationId == MemberRepairs.Everywhere)
            {
                await CopyAsync(profiles, cancellationToken);
            }
            else
            {
                await CopyToAsync(organizationId, profiles, cancellationToken);
            }
        }
    }

    /// <summary>
    /// Logs copies that failed in an organization.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="code">The organization's code.</param>
    /// <param name="exception">The failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Member copies in organization {Code} failed; they are written again later")]
    private static partial void LogFailed(ILogger logger, string code, Exception exception);

    /// <summary>
    /// The organizations of accounts: memberships and participations.
    /// </summary>
    /// <param name="ids">The accounts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The pairs.</returns>
    private async Task<List<(Guid UserId, Guid OrganizationId)>> GetOrganizationsOfAsync(List<Guid> ids, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var master = scope.ServiceProvider.GetRequiredService<MasterDbContext>();
        var members = await master.Memberships
            .AsNoTracking()
            .Where(m => ids.Contains(m.UserId))
            .Select(static m => new { m.UserId, m.OrganizationId })
            .ToListAsync(cancellationToken);
        var guests = await master.Participations
            .AsNoTracking()
            .Where(p => ids.Contains(p.UserId))
            .Select(static p => new { p.UserId, p.OrganizationId })
            .ToListAsync(cancellationToken);
        return [.. members.Concat(guests).Select(static m => (m.UserId, m.OrganizationId)).Distinct()];
    }

    /// <summary>
    /// Writes profiles to one organization, or queues them when it is behind or fails.
    /// </summary>
    /// <param name="organizationId">The organization.</param>
    /// <param name="profiles">The profiles.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>A task.</returns>
    private async Task CopyToAsync(Guid organizationId, List<MemberProfile> profiles, CancellationToken cancellationToken)
    {
        // A suspended organization's database refuses connections; its copies are repaired when it is resumed.
        if (profiles.Count == 0 || await registry.FindAsync(organizationId, cancellationToken) is not { IsActive: true } organization)
        {
            return;
        }

        if (!schema.IsCurrent(organization))
        {
            repairs.Add(organizationId, profiles.Select(static p => p.Id));
            return;
        }

        try
        {
            await organizations.RunAsync(organization, services => MemberSync.CopyAsync(services.GetRequiredService<OrganizationDbContext>(), profiles, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            LogFailed(logger, organization.Code, exception);
            repairs.Add(organizationId, profiles.Select(static p => p.Id));
        }
    }
}
