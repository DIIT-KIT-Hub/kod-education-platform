using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.Scim.Connections.Domain;
using ODC.Modules.Integrations.Scim.Connections.Dtos;
using ODC.Modules.Integrations.Scim.Connections.Options;
using ODC.Modules.Integrations.Scim.Connections.Persistence;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Access;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.Scim.Connections.Services;

/// <summary>
/// What creating a connection, renewing its token and revoking it share: which connections an administrator sees, and the one
/// transaction in which a change is saved with its entry in the organization's trail and its e-mail.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="organizationDb">The organization's database (its trail).</param>
/// <param name="organization">The organization.</param>
/// <param name="scope">What the administrator administers.</param>
/// <param name="saves">Holds the administrator's sign-in.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="outbox">The e-mails.</param>
/// <param name="email">The cabinet's address.</param>
/// <param name="address">The address of SCIM here.</param>
/// <param name="options">The limits.</param>
/// <param name="time">The clock.</param>
internal sealed class ScimIssuing(
    MasterDbContext db,
    OrganizationDbContext organizationDb,
    OrganizationContext organization,
    IAccessScope scope,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> email,
    ScimAddress address,
    IOptions<ScimOptions> options,
    TimeProvider time)
{
    /// <summary>The code of a life out of the limits.</summary>
    public const string LifetimeCode = "scim_token_lifetime";

    /// <summary>
    /// The connections of this organization whose unit the administrator manages people in.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The query.</returns>
    public async Task<IQueryable<ScimConnection>> FindAsync(CancellationToken cancellationToken)
    {
        var here = organization.Require().Id;
        var connections = db.ScimConnections.Where(c => c.OrganizationId == here);
        var administered = await scope.GetAdministrationScopeAsync(Permissions.Users.Manage, cancellationToken);
        return administered.Units is { } units ? connections.Where(c => units.Contains(c.OrganizationUnitId)) : connections;
    }

    /// <summary>
    /// Whether a token may live so long.
    /// </summary>
    /// <param name="days">The days.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public Error? CheckLifetime(int days)
        => days >= 1 && days <= options.Value.LongestLifetimeDays
            ? null
            : Error.Validation(Texts.T("Токен може діяти від 1 до {0} днів.", options.Value.LongestLifetimeDays), LifetimeCode);

    /// <summary>
    /// Gives a connection a token and tells the administrator, while their sign-in stands.
    /// </summary>
    /// <param name="me">The administrator.</param>
    /// <param name="find">Reads or makes the connection inside the transaction.</param>
    /// <param name="action">The audited action.</param>
    /// <param name="days">For how many days the token works.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token.</returns>
    public Task<Result<ScimTokenDto>> IssueAsync(Guid me, Func<CancellationToken, Task<Result<ScimConnection>>> find, string action, int days, CancellationToken cancellationToken)
        => DomainErrors.RunGuardedAsync(() => SaveAsync<ScimTokenDto>(
            async ct =>
            {
                await saves.EnsureSignInStandsAsync(me, SignInLock.FamilyAndAccount, ct);
                var found = await find(ct);
                if (!found.IsSuccess)
                {
                    return found.Error;
                }

                var connection = found.Value;
                var (token, hash) = ScimToken.Create(connection.Id);
                connection.Issue(hash, time.GetUtcNow().AddDays(days));
                Audit(action, connection, $", діє до {connection.ExpiresAt:yyyy-MM-dd}");
                var administrator = await db.Users.AsNoTracking().SingleAsync(u => u.Id == me, ct);
                if (outbox.IsEnabled && !string.IsNullOrEmpty(administrator.Email))
                {
                    outbox.Enqueue(ScimEmails.Issued(administrator, email.Value.SiteUrl, connection.Name, organization.Require().Name, connection.ExpiresAt));
                }

                return new ScimTokenDto(connection.Id, token, address.Build(), connection.ExpiresAt);
            },
            HasTokenAsync,
            cancellationToken));

    /// <summary>
    /// Runs a change of the connections of this organization, one at a time, and saves it in both databases: the entry stands
    /// in the organization's trail before the change is committed.
    /// </summary>
    /// <typeparam name="T">What the change answers.</typeparam>
    /// <param name="change">The change; nothing is saved when it refuses.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public Task<Result<T>> ChangeAsync<T>(Func<CancellationToken, Task<Result<T>>> change, CancellationToken cancellationToken)
        => SaveAsync(change, static (_, _) => Task.FromResult(false), cancellationToken);

    /// <summary>
    /// Adds the entry of a change.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <param name="connection">The connection.</param>
    /// <param name="more">What else to tell.</param>
    public void Audit(string action, ScimConnection connection, string more)
    {
        ArgumentNullException.ThrowIfNull(connection);
        audit.Add(action, nameof(ScimConnection), connection.Id.ToString(), $"З'єднання SCIM «{connection.Name}» ({ScimToken.ShowBeginning(connection.Id)}…){more}", AuditTrail.Organization);
    }

    /// <summary>
    /// Whether a connection has the token an answer holds.
    /// </summary>
    /// <param name="issued">The answer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether it was saved.</returns>
    private async Task<bool> HasTokenAsync(ScimTokenDto issued, CancellationToken cancellationToken)
    {
        var hash = ScimToken.Read(issued.Token)?.SecretHash;
        return hash is not null && await db.ScimConnections.AnyAsync(c => c.Id == issued.Id && c.TokenHash == hash, cancellationToken);
    }

    /// <summary>
    /// Runs a change under the lock of the organization's connections and saves it in both databases.
    /// </summary>
    /// <typeparam name="T">What the change answers.</typeparam>
    /// <param name="change">The change; nothing is saved when it refuses.</param>
    /// <param name="wasSaved">Whether the change of an answer stands, when the answer to its commit was lost.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    private Task<Result<T>> SaveAsync<T>(Func<CancellationToken, Task<Result<T>>> change, Func<T, CancellationToken, Task<bool>> wasSaved, CancellationToken cancellationToken)
        => ModelRules.InTransactionAsync(
            db,
            async ct =>
            {
                // The transaction may run again after a broken connection: nothing of the attempt before it stays.
                audit.Discard();
                outbox.Discard();
                db.DiscardChanges();
                var key = $"scim-connections:{organization.Require().Id:N}";
                await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", ct);
                var result = await change(ct);
                if (result.IsSuccess)
                {
                    await db.SaveChangesAsync(ct);
                    await organizationDb.SaveChangesAsync(ct);
                }

                return result;
            },
            async (result, ct) => result.IsSuccess && await wasSaved(result.Value, ct),
            cancellationToken);
}
