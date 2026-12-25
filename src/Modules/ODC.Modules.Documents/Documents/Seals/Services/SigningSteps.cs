using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Documents.Services;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Documents.Seals.Services;

/// <summary>
/// Finds what the current user may do with a key on a document now (scoped): sign it, or put the seal of its organization.
/// Which of the two is the route's choice, never the browser's; each needs a permission of its own.
/// </summary>
/// <param name="currentUser">The current user.</param>
/// <param name="acting">Whose step of the route they may take.</param>
/// <param name="seals">Who keeps the seal.</param>
internal sealed class SigningSteps(ICurrentUser currentUser, RouteActing acting, SealKeepers seals)
{
    /// <summary>
    /// The steps made with a key.
    /// </summary>
    private static readonly ParticipantRole[] Roles = [ParticipantRole.Sign, ParticipantRole.Seal];

    /// <summary>
    /// Why a person the route waits for may not act: they hold the permission of the step no more.
    /// </summary>
    /// <param name="documents">The documents of one package.</param>
    /// <param name="userId">The person, for whom no step was found.</param>
    /// <returns>The refusal, or <see langword="null"/> when nothing is awaited of them.</returns>
    public static Error? Refusal(IReadOnlyList<Document> documents, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (documents.Any(d => d.IsAwaiting(userId, ParticipantRole.Seal)))
        {
            return SealKeepers.CannotSeal();
        }

        return documents.Any(d => d.IsAwaiting(userId, ParticipantRole.Sign)) ? DocumentService.CannotSign() : null;
    }

    /// <summary>
    /// Finds the step one document waits for the user to take with a key.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step: their own first, else that of whom they stand in for; or <see langword="null"/>.</returns>
    public Task<SigningStep?> FindAsync(Document document, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        return FindAsync([document], role => acting.FindAsync(document, userId, role, cancellationToken), userId, cancellationToken);
    }

    /// <summary>
    /// Finds the step a document with its annexes waits for the user to take with a key, on any of them.
    /// </summary>
    /// <param name="package">The package with its routes.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step, or <see langword="null"/>.</returns>
    public Task<SigningStep?> FindAsync(DocumentPackage package, Guid userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        return FindAsync(package.Documents, role => acting.FindAsync(package, userId, role, cancellationToken), userId, cancellationToken);
    }

    /// <summary>
    /// Finds the step one document waits for the user to take, or says why they may not.
    /// </summary>
    /// <param name="document">The document with its route.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step; or 403 without the permission it needs, 409 when nothing is awaited of them.</returns>
    public async Task<Result<SigningStep>> RequireAsync(Document document, Guid userId, CancellationToken cancellationToken)
    {
        var step = await FindAsync(document, userId, cancellationToken);
        return step is not null
            ? step
            : Refusal([document], userId) ?? Error.Conflict(Texts.T("Документ зараз не очікує Вашого підпису."));
    }

    /// <summary>
    /// Finds the step some documents of one package wait for the user to take.
    /// </summary>
    /// <param name="documents">The documents: all of one unit.</param>
    /// <param name="find">Finds whose step of a role they may take.</param>
    /// <param name="userId">The current user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The step, or <see langword="null"/>.</returns>
    private async Task<SigningStep?> FindAsync(IReadOnlyList<Document> documents, Func<ParticipantRole, Task<ActingStep?>> find, Guid userId, CancellationToken cancellationToken)
    {
        // A step of one's own comes before that of an absent colleague, whatever each asks for.
        foreach (var role in Roles.OrderByDescending(r => documents.Any(d => d.IsAwaiting(userId, r))))
        {
            var may = role == ParticipantRole.Seal
                ? await seals.MaySealAsync(documents[0].OrganizationUnitId, cancellationToken)
                : currentUser.Has(Permissions.Documents.Sign);
            if (may && await find(role) is { } step)
            {
                return new SigningStep(step, role);
            }
        }

        return null;
    }
}
