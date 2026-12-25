using Microsoft.EntityFrameworkCore;
using ODC.Modules.Documents.DocumentTypes.Persistence;
using ODC.Modules.Documents.Letterheads.Domain;
using ODC.Modules.Documents.Letterheads.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Shared.Auditing;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Letterheads.Services;

/// <summary>
/// What the slices of the letterheads share: their refusals and their save.
/// </summary>
/// <param name="db">The organization's database.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class LetterheadService(OrganizationDbContext db, IAuditLogger audit)
{
    /// <summary>
    /// The error code of a name another letterhead has.
    /// </summary>
    public const string TakenErrorCode = "letterhead_taken";

    /// <summary>
    /// The error code of a deletion of a letterhead a type prints on.
    /// </summary>
    public const string InUseErrorCode = "letterhead_in_use";

    /// <summary>
    /// The error code of one letterhead too many.
    /// </summary>
    public const string LimitErrorCode = "letterhead_limit";

    /// <summary>
    /// The error of a letterhead that does not exist in this organization's database.
    /// </summary>
    /// <returns>The error.</returns>
    public static Error NotFound() => Error.NotFound(Texts.T("Бланк не знайдено."));

    /// <summary>
    /// The error of a deletion of a letterhead a type prints on.
    /// </summary>
    /// <returns>The refusal.</returns>
    public static Error InUse()
        => Error.Conflict(Texts.T("Цей бланк обрано для виду документа, тому його не можна видалити. Зробіть його неактивним, щоб його більше не обирали."), InUseErrorCode);

    /// <summary>
    /// Whether a type prints its documents on a letterhead.
    /// </summary>
    /// <param name="id">The letterhead.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether one does.</returns>
    public Task<bool> IsUsedAsync(Guid id, CancellationToken cancellationToken) => db.DocumentTypes.AnyAsync(t => t.LetterheadId == id, cancellationToken);

    /// <summary>
    /// Whether another letterhead has a name.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="id">The letterhead that may have it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The refusal, or <see langword="null"/>.</returns>
    public async Task<Error?> CheckNameAsync(string? name, Guid? id, CancellationToken cancellationToken)
    {
        var wanted = name?.Trim() ?? string.Empty;
        return await db.Letterheads.AnyAsync(l => l.Name == wanted && l.Id != id, cancellationToken) ? Taken() : null;
    }

    /// <summary>
    /// Saves the change with its audit entry; a name another request took meanwhile is refused like one taken before.
    /// </summary>
    /// <param name="letterhead">The letterhead.</param>
    /// <param name="auditAction">The audit action code.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public async Task<Result> SaveAsync(Letterhead letterhead, string auditAction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(letterhead);
        audit.Add(auditAction, nameof(Letterhead), letterhead.Id.ToString(), $"«{letterhead.Name}»");
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsUniqueViolation(exception, LetterheadConfiguration.NameIndex))
        {
            return Taken();
        }
        catch (DbUpdateException exception) when (DatabaseErrors.IsForeignKeyViolation(exception) && db.Entry(letterhead).State == EntityState.Deleted)
        {
            // A type chose it between the check and the deletion.
            return InUse();
        }
    }

    /// <summary>
    /// The error of a name another letterhead has.
    /// </summary>
    /// <returns>The conflict.</returns>
    private static Error Taken() => Error.Conflict(Texts.T("Бланк із такою назвою вже є. Вкажіть іншу."), TakenErrorCode);
}
