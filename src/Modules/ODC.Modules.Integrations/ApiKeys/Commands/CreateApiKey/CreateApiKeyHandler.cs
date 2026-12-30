using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Integrations.ApiKeys.Domain;
using ODC.Modules.Integrations.ApiKeys.Dtos;
using ODC.Modules.Integrations.ApiKeys.Options;
using ODC.Modules.Integrations.ApiKeys.Persistence;
using ODC.Modules.Integrations.ApiKeys.Services;
using ODC.Platform.Infrastructure.Identity.Accounts;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.Platform.Shared.Email;
using ODC.Platform.Shared.Errors;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Integrations.ApiKeys.Commands.CreateApiKey;

/// <summary>
/// Creates the key while the person's sign-in stands, tells them by e-mail and answers the key once.
/// </summary>
/// <param name="db">The master database.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="organization">The organization of the request.</param>
/// <param name="saves">Checks that the sign-in stands and locks the account.</param>
/// <param name="audit">The audit trail.</param>
/// <param name="outbox">The e-mail queue.</param>
/// <param name="email">The address of the cabinet.</param>
/// <param name="options">The limits of the keys.</param>
/// <param name="time">The clock.</param>
internal sealed class CreateApiKeyHandler(
    MasterDbContext db,
    ICurrentUser currentUser,
    OrganizationContext organization,
    AccountSaves saves,
    IAuditLogger audit,
    IEmailOutbox outbox,
    IOptions<EmailOptions> email,
    IOptions<ApiKeyOptions> options,
    TimeProvider time) : IRequestHandler<CreateApiKeyCommand, Result<CreatedApiKeyDto>>
{
    /// <summary>The code of the refusal of a scope that is not offered.</summary>
    public const string ScopeCode = "api_key_scope";

    /// <summary>The code of the refusal of a life that is too long.</summary>
    public const string LifetimeCode = "api_key_lifetime";

    /// <summary>The code of the refusal of one key too many.</summary>
    public const string LimitCode = "api_key_limit";

    /// <summary>The code of the refusal of a key where the person does not work.</summary>
    public const string MembersOnlyCode = "api_key_members_only";

    /// <inheritdoc />
    public async Task<Result<CreatedApiKeyDto>> HandleAsync(CreateApiKeyCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        // A key works with the permissions of a member, so a platform administrator at work elsewhere has none there.
        if (organization.Access != OrganizationAccess.Member)
        {
            return Error.Conflict(Texts.T("Ключ API можна створити лише в організації, де Ви працюєте."), MembersOnlyCode);
        }

        var scopes = ApiKeyScopes.All.Where(s => request.Scopes.Contains(s, StringComparer.Ordinal)).ToList();
        if (scopes.Count != request.Scopes.Distinct(StringComparer.Ordinal).Count() || !ApiKeyScopes.AreAllowed(scopes, currentUser.Has))
        {
            return Error.Validation(Texts.T("Оберіть дозволи з переліку: ключ може мати лише ті, що є у Вас, а дозволи на документи — разом із переглядом документів."), ScopeCode);
        }

        if (request.LifetimeDays < 1 || request.LifetimeDays > options.Value.LongestLifetimeDays)
        {
            return Error.Validation(Texts.T("Ключ API може діяти від 1 до {0} днів.", options.Value.LongestLifetimeDays), LifetimeCode);
        }

        return await DomainErrors.RunGuardedAsync(() => ModelRules.InTransactionAsync(
            db,
            ct => CreateAsync(me, request, scopes, ct),
            async (created, ct) => created.IsSuccess && await db.ApiKeys.AnyAsync(k => k.Id == created.Value.Id, ct),
            cancellationToken));
    }

    /// <summary>
    /// Saves the key with its audit entry and its e-mail; the lock of the limit keeps the count, and that of the account the
    /// security stamp, as they were read until the commit.
    /// </summary>
    /// <param name="me">The owner.</param>
    /// <param name="request">The request.</param>
    /// <param name="scopes">The scopes, checked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key.</returns>
    private async Task<Result<CreatedApiKeyDto>> CreateAsync(Guid me, CreateApiKeyCommand request, List<string> scopes, CancellationToken cancellationToken)
    {
        // The transaction may run again after a broken connection: nothing of the attempt before it stays.
        audit.Discard();
        outbox.Discard();
        db.DiscardChanges();
        await CountLimits.LockAsync(db, "api-keys", me, cancellationToken);
        await saves.EnsureSignInStandsAsync(me, SignInLock.FamilyAndAccount, cancellationToken);

        var now = time.GetUtcNow();
        var limit = options.Value.MaxPerPerson;
        if (await db.ApiKeys.CountAsync(k => k.UserId == me && k.EndedAt == null && k.ExpiresAt > now, cancellationToken) >= limit)
        {
            return Error.Conflict(Texts.T("У Вас уже {0} чинних ключів API — це найбільша кількість. Відкличте зайвий і створіть новий.", limit), LimitCode);
        }

        var owner = await db.Users.AsNoTracking().SingleAsync(u => u.Id == me, cancellationToken);
        var here = organization.Require();

        // Random, not ordered by time: its first characters are what the lists show.
        var id = Guid.NewGuid();
        var (token, hash) = ApiKeyToken.Create(id);
        var key = new ApiKey(id, me, here.Id, request.Name, hash, scopes, JwtTokenService.StampFingerprint(owner.SecurityStamp), now, now.AddDays(request.LifetimeDays));
        db.ApiKeys.Add(key);
        audit.Add(
            AuditActions.ApiKeyCreated,
            nameof(ApiKey),
            id.ToString(),
            $"Ключ API «{key.Name}» ({ApiKeyToken.ShowBeginning(id)}…), організація {here.Code}, діє до {key.ExpiresAt:yyyy-MM-dd}, дозволи: {string.Join(", ", scopes)}",
            AuditTrail.Platform);
        if (outbox.IsEnabled && !string.IsNullOrEmpty(owner.Email))
        {
            outbox.Enqueue(ApiKeyEmails.Created(owner, email.Value.SiteUrl, key.Name, here.Name, key.ExpiresAt));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new CreatedApiKeyDto(id, token, key.ExpiresAt);
    }
}
