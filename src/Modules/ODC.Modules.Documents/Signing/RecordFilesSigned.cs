using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Persistence;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Auditing;
using ODC.Platform.Shared.Domain.Audit;
using ODC.SharedKernel;
using ODC.SharedKernel.Localization;

namespace ODC.Modules.Documents.Signing;

/// <summary>
/// The file signing tool's journal: the browser reports what it signed (names and parameters, never the content). Files
/// are signed in the browser and never reach the server, so the audit entry is the only server-side trace. It records
/// what the person says they did, not a proof: no certificate data (the server could not check it), control characters
/// taken out of the names, a level only from the known list.
/// </summary>
public static class RecordFilesSigned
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

    /// <summary>
    /// Writes the audit entry.
    /// </summary>
    /// <param name="db">The database context.</param>
    /// <param name="audit">The audit logger.</param>
    internal sealed class Handler(MasterDbContext db, IAuditLogger audit) : IRequestHandler<FileSigningRecord, Result>
    {
        /// <inheritdoc />
        public async Task<Result> HandleAsync(FileSigningRecord request, CancellationToken cancellationToken)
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

    /// <summary>
    /// <c>POST /api/v1/signing/journal</c>.
    /// </summary>
    internal sealed class Endpoint : IEndpoint
    {
        /// <inheritdoc />
        public void Map(IEndpointRouteBuilder api) => api.MapPost("signing/journal", HandleAsync).WithTags("Signing");

        /// <summary>
        /// Records that the current user signed files with the file signing tool.
        /// </summary>
        /// <param name="record">The file names and signature parameters.</param>
        /// <param name="handler">The handler.</param>
        /// <param name="cancellationToken">The cancellation token.</param>
        /// <returns>204 on success.</returns>
        private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
            FileSigningRecord record,
            IRequestHandler<FileSigningRecord, Result> handler,
            CancellationToken cancellationToken)
            => (await handler.HandleAsync(record, cancellationToken)).ToNoContent();
    }
}
