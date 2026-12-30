using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.SignerGroups.Domain;
using ODC.Modules.Documents.SignerGroups.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.SignerGroups.Services;

/// <summary>
/// The shared rules of the groups of signers (scoped).
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class SignerGroupService(OrganizationDbContext db, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a name another group has.
    /// </summary>
    public const string NameTakenCode = "signer_group_name_taken";

    /// <summary>
    /// The error of a group that is not there.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Групу не знайдено."));

    /// <summary>
    /// Checks that everybody put into a group works in the organization; who was in it before may stay.
    /// </summary>
    /// <param name="people">The people.</param>
    /// <param name="present">Who is in the group now.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckPeopleAsync(IReadOnlyCollection<Guid> people, IReadOnlyCollection<Guid> present, CancellationToken cancellationToken)
    {
        var added = people.Except(present).ToList();
        var working = await db.Members.AsNoTracking().CountAsync(m => added.Contains(m.Id) && m.IsActive && m.Positions.Any(), cancellationToken);
        return working == added.Count ? null : Error.Validation(Texts.T("До групи можна додати лише працівників організації."));
    }

    /// <summary>
    /// Saves a change of a group with its audit entry.
    /// </summary>
    /// <param name="group">The group.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(SignerGroup group, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(group);
        Revisions.CountParts<SignerGroup, SignerGroupMember>(db, group, static g => g.Name);
        audit.Add(auditAction, nameof(SignerGroup), group.Id.ToString(), $"«{group.Name}»");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, SignerGroupConfiguration.NameIndex))
        {
            return Error.Conflict(Texts.T("Група з такою назвою вже є. Вкажіть іншу назву."), NameTakenCode);
        }
    }
}
