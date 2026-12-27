using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ODC.Modules.Documents.Documents.Domain;
using ODC.Modules.Documents.Signing.Domain;
using ODC.Modules.Documents.Signing.Options;
using ODC.Modules.Documents.Signing.Persistence;
using ODC.Platform.Infrastructure.Persistence.Contexts;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Identity;
using ODC.Platform.Shared.Paging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Signing.Queries.ListSignedFiles;

/// <summary>
/// Lists the current user's signed files of this organization.
/// </summary>
/// <param name="db">The database context.</param>
/// <param name="currentUser">The current user.</param>
/// <param name="options">The signing settings.</param>
internal sealed class ListSignedFilesHandler(OrganizationDbContext db, ICurrentUser currentUser, IOptions<SigningOptions> options)
    : IRequestHandler<ListSignedFilesQuery, Result<SignedFilesDto>>
{
    /// <inheritdoc />
    public async Task<Result<SignedFilesDto>> HandleAsync(ListSignedFilesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (currentUser.Id is not { } me)
        {
            return Error.Unauthorized();
        }

        var mine = db.SignedFiles.AsNoTracking().Where(f => f.OwnerId == me);
        var used = await mine.SumAsync(static f => (long?)f.TotalSize, cancellationToken) ?? 0;
        if (request.Search is { } search)
        {
            var term = search;
            mine = mine.Where(f => f.Title.Contains(term));
        }

        var page = await (request.SortBy switch
            {
                "title" => mine.OrderByDirection(static f => f.Title, request.IsDescending),
                "format" => OrderByFormat(mine, request.IsDescending),
                "check" => OrderByCheck(mine, request.IsDescending),
                "size" => mine.OrderByDirection(static f => f.TotalSize, request.IsDescending),
                "created" => mine.OrderByDirection(static f => f.CreatedAt, request.IsDescending),
                _ => mine.OrderByDescending(static f => f.CreatedAt),
            })
            .ThenById()
            .Select(static f => new SignedFileDto(
                f.Id,
                f.Title,
                f.FileCount,
                f.Format,
                f.Packaging,
                f.Level,
                f.Signature.FileName,
                f.TotalSize,
                f.CreatedAt,
                f.SignedAt,
                f.Check,
                f.Unverified,
                f.Certificate == null ? null : f.Certificate.SubjectFullName,
                f.Certificate == null ? null : f.Certificate.IssuerName,
                f.Originals.OrderBy(static o => o.File.FileName).Select(static o => new SignedFileOriginalDto(o.Id, o.File.FileName, o.File.Size)).ToList()))
            .ToPagedResultAsync(request, cancellationToken);
        return new SignedFilesDto(page, used, options.Value.SignedFiles.PersonQuota());
    }

    /// <summary>
    /// Orders the files by the format as the list names it (ASiC-E, ASiC-S, CAdES, PAdES, XAdES), then by the level: the
    /// column keeps the names of the enum, not those shown.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <param name="descending">Whether the order is descending.</param>
    /// <returns>The ordered files.</returns>
    private static IOrderedQueryable<SignedFile> OrderByFormat(IQueryable<SignedFile> files, bool descending)
    {
        var ordered = files.OrderByDirection(
            static f => f.Format == SignatureFormat.AsicE ? 0 : f.Format == SignatureFormat.AsicS ? 1 : f.Format == SignatureFormat.CAdES ? 2 : f.Format == SignatureFormat.PAdES ? 3 : 4,
            descending);
        return descending ? ordered.ThenByDescending(static f => f.Level) : ordered.ThenBy(static f => f.Level);
    }

    /// <summary>
    /// Orders the files by the check as the list shows it: the verified ones by the name of the signer, then those the server
    /// did not verify.
    /// </summary>
    /// <param name="files">The files.</param>
    /// <param name="descending">Whether the order is descending.</param>
    /// <returns>The ordered files.</returns>
    private static IOrderedQueryable<SignedFile> OrderByCheck(IQueryable<SignedFile> files, bool descending)
    {
        var ordered = files.OrderByDirection(static f => f.Check == null ? 1 : 0, descending);
        return descending
            ? ordered.ThenByDescending(static f => f.Certificate == null ? null : f.Certificate.SubjectFullName)
            : ordered.ThenBy(static f => f.Certificate == null ? null : f.Certificate.SubjectFullName);
    }
}
