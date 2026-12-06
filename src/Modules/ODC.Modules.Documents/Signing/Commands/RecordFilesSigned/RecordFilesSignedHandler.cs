using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Commands.RecordFilesSigned;

/// <summary>
/// Writes the audit entry.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="audit">The audit logger.</param>
internal sealed class RecordFilesSignedHandler(MasterDbContext db, IAuditLogger audit) : IRequestHandler<RecordFilesSignedCommand, Result>
{
    /// <summary>
    /// The most files one signature may cover (the signing tool allows fewer).
    /// </summary>
    private const int MaxFiles = 50;

    /// <summary>
    /// The longest file name kept in the log.
    /// </summary>
    private const int MaxNameLength = 255;

    /// <summary>
    /// The signature levels the signing tool offers.
    /// </summary>
    private static readonly string[] Levels = ["B-B", "B-T", "B-LT", "B-LTA"];

    /// <inheritdoc />
    public async Task<Result> HandleAsync(RecordFilesSignedCommand request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        var names = request.FileNames
            .Select(static n => Path.GetFileName(new string([.. (n ?? string.Empty).Where(static c => !char.IsControl(c))]).Trim()))
            .Where(static n => n.Length > 0)
            .Select(static n => n.Length > MaxNameLength ? n[..MaxNameLength] : n)
            .ToList();
        if (names.Count is 0 or > MaxFiles)
        {
            return Error.Validation(Texts.T("Некоректний перелік підписаних файлів."));
        }

        var level = request.Level?.Trim();
        if (!Enum.IsDefined(request.Format) || (!string.IsNullOrEmpty(level) && !Levels.Contains(level, StringComparer.Ordinal)))
        {
            return Error.Validation(Texts.T("Некоректні параметри підпису."));
        }

        var parameters = string.IsNullOrEmpty(level) ? request.Format.ToString() : $"{request.Format} {level}";
        audit.Add(AuditActions.FilesSigned, details: $"{string.Join(", ", names)}: {parameters}");
        await db.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
